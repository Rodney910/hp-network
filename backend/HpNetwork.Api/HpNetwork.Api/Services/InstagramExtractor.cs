using System.Text.Json;
using System.Text.RegularExpressions;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class InstagramExtractor(IInstaloader loader, IMemoryCache cache, InstagramRateLimit limit,
    ILogger<InstagramExtractor> logger, IConfiguration? config = null)
{
    private readonly TimeSpan lifetime = TimeSpan.FromMinutes(Math.Clamp(config?.GetValue("Instagram:CacheMinutes", 10) ?? 10, 1, 60));
    internal sealed record Listing(string Id, string Shortcode, string Owner, string? Caption, int? MediaType,
        string[]? Coauthors);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static bool InvalidPayload(Exception e) => e is InvalidDataException or JsonException or
        KeyNotFoundException or InvalidOperationException or ArgumentException or FormatException;

    internal async Task<Listing[]?> ListAsync(string username, CancellationToken ct, int offset = 0)
    {
        var data = await loader.QueryAsync("list", offset == 0 ? username : $"{username}:{offset}", ct);
        if (data is null) return null;
        try
        {
            var rows = data.Value.Deserialize<Listing[]>(Json);
            if (rows is null || rows.Length > 50 || rows.Any(r => r is null ||
                !long.TryParse(r.Id, out var id) || id <= 0 || string.IsNullOrWhiteSpace(r.Owner) ||
                !Regex.IsMatch(r.Shortcode ?? "", @"\A[A-Za-z0-9_-]{1,64}\z")))
                throw new InvalidDataException("Invalid Instagram listing.");
            return rows;
        }
        catch (Exception ex) when (InvalidPayload(ex))
        {
            logger.LogWarning("Invalid Instaloader listing for {Username}", username);
            return null;
        }
    }

    internal async Task<(List<InstagramItem> Items, int Skipped)> ReadAsync(HttpClient client, string username,
        IReadOnlyDictionary<string, InstagramPost> previous, CancellationToken ct)
    {
        var rows = await ListAsync(username, ct);
        if (limit.Paused) throw new HttpRequestException("Instagram paused.");
        if (rows is null) return await InstagramScraper.ReadAsync(client, username, ct);

        // An unchanged listing needs no post requests. Refresh expired preview URLs when needed.
        var pending = rows.DistinctBy(r => r.Shortcode).Where(row =>
            !previous.TryGetValue(row.Shortcode, out var old) || old.Id != row.Id ||
            old.OwnerUsername != row.Owner || (row.Caption != null && row.Caption.Trim() != old.Caption) ||
            (!old.Username.Equals(username, StringComparison.OrdinalIgnoreCase) &&
                !old.Profiles.Any(p => p.Username.Equals(username, StringComparison.OrdinalIgnoreCase))) ||
            (row.Coauthors != null && (old.Coauthors == null || !row.Coauthors
                .ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(old.Coauthors))) ||
            old.Media.Any(m => m.PreviewUrl is null && m.AssetId != null)).ToArray();
        if (pending.Length == 0) return ([], 0);

        // The profile embed can supply exact timestamps and previews for multiple recent posts at once.
        var recent = new Dictionary<string, InstagramItem>();
        try
        {
            var profile = await InstagramScraper.ReadAsync(client, username, ct);
            foreach (var post in profile.Items) recent[post.Shortcode] = post;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && !limit.Paused &&
            CanUseAlternate(ex))
        {
            logger.LogDebug("Profile embed unavailable for {Username}. Reading individual posts.", username);
        }

        return await ResolveAsync(client, username, pending, recent, previous, ct);
    }

    internal async Task<(List<InstagramItem> Items, int Skipped)> ResolveAsync(HttpClient client, string username,
        Listing[] pending, Dictionary<string, InstagramItem> recent,
        IReadOnlyDictionary<string, InstagramPost> previous, CancellationToken ct)
    {
        var items = new List<InstagramItem>();
        var skipped = 0;
        foreach (var row in pending)
        {
            ct.ThrowIfCancellationRequested();
            if (limit.Paused) { skipped = pending.Length - items.Count; break; }
            if (recent.TryGetValue(row.Shortcode, out var post) && post.Id == row.Id &&
                post.Media.All(m => Uri.TryCreate(m.Url, UriKind.Absolute, out var uri) && InstagramScraper.IsMediaUrl(uri)))
            {
                items.Add(post with { Caption = row.Caption?.Trim() ?? post.Caption, Owner = row.Owner,
                    Coauthors = row.Coauthors ?? post.Coauthors });
                continue;
            }
            try
            {
                var detail = await DetailAsync(client, row.Shortcode, row.MediaType == 1 ? row.Id : null, ct);
                if (detail.Assets is not { Length: > 0 } assets) { skipped++; continue; }
                previous.TryGetValue(row.Shortcode, out var prior);
                // The ID carries creation time, which can precede publication (especially for videos).
                var published = detail.Published ?? prior?.Published ??
                    DateTimeOffset.FromUnixTimeMilliseconds((long.Parse(row.Id) >> 23) + 1314220021721L);
                items.Add(new(row.Id, row.Shortcode, published, row.Caption?.Trim() ?? detail.Caption ?? prior?.Caption ?? "",
                    assets, detail.Owner ?? row.Owner, detail.Coauthors ?? row.Coauthors,
                    detail.Published is null && (prior?.EstimatedDate ?? true)));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && (InvalidPayload(ex) ||
                ex is HttpRequestException or OperationCanceledException))
            {
                skipped++;
                logger.LogWarning("Could not load Instagram post {Code}: {Reason}", row.Shortcode, ex.GetType().Name);
            }
        }
        for (var i = 0; i < items.Count && !limit.Paused; i++)
        {
            var item = items[i];
            if ((item.Coauthors is null && !StringComparer.OrdinalIgnoreCase.Equals(item.Owner, username)) ||
                string.IsNullOrWhiteSpace(item.Caption))
            {
                var metadata = await PublicDetailAsync(item.Shortcode, ct);
                if (metadata is { Restricted: false })
                    items[i] = item with
                    {
                        Coauthors = metadata.Coauthors ?? item.Coauthors,
                        Owner = metadata.Owner ?? item.Owner,
                        Caption = string.IsNullOrWhiteSpace(metadata.Caption) ? item.Caption : metadata.Caption.Trim(),
                        Published = metadata.Published ?? item.Published,
                        EstimatedDate = item.EstimatedDate && metadata.Published is null
                    };
            }
        }
        return (items, skipped);
    }

    internal Task<InstagramScraper.Detail?> PublicDetailAsync(string code, CancellationToken ct) =>
        cache.GetSharedAsync<InstagramScraper.Detail?>("instagram:public-detail:" + code, ct, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(45);
            if (limit.Paused || await loader.QueryAsync("detail", code, ct) is not { } data) return null;
            entry.AbsoluteExpirationRelativeToNow = lifetime;
            try { return InstagramScraper.ParseDetail(data, code); }
            catch (Exception ex) when (InvalidPayload(ex))
            {
                logger.LogWarning("Invalid Instaloader detail for {Code}", code);
                return null;
            }
        });

    private static bool CanUseAlternate(Exception ex) => InvalidPayload(ex) || ex is OperationCanceledException ||
        ex is HttpRequestException http && (http.StatusCode is null or System.Net.HttpStatusCode.NotFound ||
            (int)http.StatusCode >= 500);

    internal async Task<InstagramScraper.Detail> DetailAsync(HttpClient client, string code, string? singlePhotoId,
        CancellationToken ct)
    {
        var detail = await cache.GetSharedAsync("instagram:detail:" + code, ct, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = lifetime;
            if (cache.Get<InstagramScraper.Detail>("instagram:public-detail:" + code) is { Complete: true } cached)
                return cached;
            InstagramScraper.Detail? native = null;
            try
            {
                native = await InstagramScraper.ReadDetailAsync(client, code, ct, singlePhotoId);
                if (native.Restricted || native.Complete) return native;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && !limit.Paused && CanUseAlternate(ex))
            {
                logger.LogDebug("No usable detail embed for {Code}", code);
            }

            if (await PublicDetailAsync(code, ct) is { } alternate &&
                (alternate.Restricted || alternate.Complete || native is null)) return alternate;
            return native ?? throw new InvalidDataException("Missing Instagram detail.");
        });
        return detail ?? throw new InvalidDataException("Missing Instagram detail.");
    }
}
