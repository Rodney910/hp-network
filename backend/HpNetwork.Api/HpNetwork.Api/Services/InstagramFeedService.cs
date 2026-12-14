using System.Net.Http.Headers;
using System.Text.Json;

namespace HpNetwork.Api.Services;

public sealed class InstagramFeedService(IHttpClientFactory clients, IConfiguration config,
    ILogger<InstagramFeedService> logger) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private DateTimeOffset expires;
    private volatile BlogPost[] posts = [];
    public IReadOnlyList<BlogPost> Posts => posts;

    internal async Task RefreshAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (DateTimeOffset.UtcNow < expires) return;
            posts = await ReadAsync(ct);
            expires = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(config.GetValue("Instagram:CacheMinutes", 10), 1, 60));
        }
        finally { gate.Release(); }
    }

    public void Dispose() => gate.Dispose();

    private async Task<BlogPost[]> ReadAsync(CancellationToken ct)
    {
        var token = config["Instagram:AccessToken"];
        var userId = config["Instagram:UserId"];

        var accounts = config.GetSection("Instagram:Accounts").GetChildren().ToArray();
        var initial = new Dictionary<string, BlogPost>();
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
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(userId)) return initial.Values.ToArray();

        using var client = clients.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(25);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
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
                    var preview = FeedText.Preview(caption, 180);
                    var key = link.GetLeftPart(UriPartial.Path);
                    initial[key] = new(key, "@" + username, account["Author"] ?? "@" + username,
                        date, preview, image, groupId, "Instagram");
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Instagram feed unavailable for {Username}", username);
            }
        }
        return initial.Values.OrderByDescending(p => p.Published).ToArray();
    }

    private static string? ReadString(JsonElement item, string key) =>
        item.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;
}
