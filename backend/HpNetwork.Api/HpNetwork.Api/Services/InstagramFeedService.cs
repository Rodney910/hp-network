using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace HpNetwork.Api.Services;

public sealed class InstagramFeedService(IHttpClientFactory clients, IConfiguration config,
    ILogger<InstagramFeedService> logger) : BackgroundService
{
    private volatile BlogPost[] posts = [];
    public IReadOnlyList<BlogPost> Posts => posts;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var token = config["Instagram:AccessToken"];
        var userId = config["Instagram:UserId"];

        var accounts = config.GetSection("Instagram:Accounts").GetChildren().ToArray();
        var cacheFile = config["Instagram:File"] ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaroNavi", "instagram.json");
        try
        {
            if (File.Exists(cacheFile))
                posts = JsonSerializer.Deserialize<BlogPost[]>(await File.ReadAllTextAsync(cacheFile, ct)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            logger.LogWarning(ex, "Could not read the saved Instagram feed");
        }

        var initial = posts.ToDictionary(post => post.Url);
        foreach (var account in accounts)
        {
            if (!int.TryParse(account["GroupId"], out var groupId)) continue;
            foreach (var selected in account.GetSection("Posts").GetChildren())
            {
                var url = selected["Url"];
                if (!Uri.TryCreate(url, UriKind.Absolute, out var post) || post.Scheme != "https" ||
                    post.Host != "www.instagram.com" || !post.AbsolutePath.StartsWith("/p/", StringComparison.Ordinal)) continue;
                var key = post.GetLeftPart(UriPartial.Path);
                initial.TryAdd(key, new(key, "Instagram", account["Author"] ?? "@" + account["Username"],
                    selected.GetValue<DateTimeOffset?>("Published"), "", null, groupId, "Instagram"));
            }
        }
        posts = initial.Values.ToArray();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(userId)) return;

        using var client = clients.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        while (!ct.IsCancellationRequested)
        {
            var merged = posts.ToDictionary(post => post.Url);
            foreach (var account in accounts)
            {
                var username = account["Username"];
                if (string.IsNullOrEmpty(username) || !username.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.') ||
                    !int.TryParse(account["GroupId"], out var groupId)) continue;
                try
                {
                    var fields = $"business_discovery.username({username}){{media.limit(25){{caption,permalink,timestamp,media_type,media_url,thumbnail_url}}}}";
                    var version = config["Instagram:ApiVersion"] ?? "v27.0";
                    var url = $"https://graph.facebook.com/{version}/{Uri.EscapeDataString(userId)}?fields={Uri.EscapeDataString(fields)}";
                    using var response = await client.GetAsync(url, ct);
                    response.EnsureSuccessStatusCode();
                    using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                    var media = document.RootElement.GetProperty("business_discovery").GetProperty("media").GetProperty("data");
                    foreach (var entry in media.EnumerateArray())
                    {
                        var permalink = ReadString(entry, "permalink");
                        if (!Uri.TryCreate(permalink, UriKind.Absolute, out var link) ||
                            link.Scheme != "https" || link.Host is not ("instagram.com" or "www.instagram.com") ||
                            !DateTimeOffset.TryParse(ReadString(entry, "timestamp"), out var date)) continue;
                        var caption = (ReadString(entry, "caption") ?? "").Trim();
                        var image = ReadString(entry, ReadString(entry, "media_type") == "VIDEO" ? "thumbnail_url" : "media_url");
                        var preview = string.Concat(caption.EnumerateRunes().Take(180).Select(r => r.ToString()));
                        var key = link.GetLeftPart(UriPartial.Path);
                        merged[key] = new(key, "@" + username, account["Author"] ?? "@" + username,
                            date, preview, image, groupId, "Instagram");
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Instagram feed unavailable for {Username}", username);
                }
            }
            var snapshot = merged.Values.OrderByDescending(p => p.Published).ThenBy(p => p.Url, StringComparer.Ordinal).ToArray();
            posts = snapshot;
            if (snapshot.Length > 0)
            {
                try { await FeedStorage.SaveAsync(cacheFile, snapshot, ct); }
                catch (IOException ex) { logger.LogWarning(ex, "Could not save Instagram posts"); }
            }
            await Task.Delay(TimeSpan.FromMinutes(30), ct);
        }
    }

    private static string? ReadString(JsonElement item, string key) =>
        item.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;
}
