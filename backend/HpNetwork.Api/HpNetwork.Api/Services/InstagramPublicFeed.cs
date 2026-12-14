using System.Security.Cryptography;
using System.Text;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Scrapers;

namespace HpNetwork.Api.Services;

public sealed record InstagramMedia(string FileName, bool Video, string? AssetId = null, Uri? PendingUrl = null);
public sealed record InstagramPost(string Id, string Shortcode, int GroupId, string Author,
    string Username, DateTimeOffset Published, string Caption, InstagramMedia[] Media)
{
    internal BlogPost ToFeed()
    {
        var split = Caption.IndexOf('\n');
        var title = (split < 0 ? Caption : Caption[..split]).Trim();
        var excerpt = split < 0 ? "" : FeedText.Preview(Caption.AsSpan(split + 1).Trim(), 180);
        var photos = new string[Media.Length];
        string?[]? videos = null;
        for (var i = 0; i < Media.Length; i++)
        {
            photos[i] = Media[i].FileName;
            if (!Media[i].Video) continue;
            videos ??= new string?[Media.Length];
            videos[i] = $"{Shortcode}/{i}";
        }
        return new($"https://www.instagram.com/p/{Shortcode}/", title, Author, Published,
            excerpt, photos.FirstOrDefault(), GroupId, "Instagram", photos, videos);
    }
}

public sealed class InstagramPublicFeed(ProfileCache profiles, IHttpClientFactory clients,
    IConfiguration config, InstagramRateLimit limit, ILogger<InstagramPublicFeed> logger) : BackgroundService
{
    private sealed record Account(string Username, int GroupId, string Author);
    private readonly int concurrency = Math.Clamp(config.GetValue("Instagram:ParallelAccounts", 4), 1, 8);
    private readonly SemaphoreSlim[] previewLocks = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private readonly SemaphoreSlim previewSlots = new(4, 4);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> retries = new();
    private static string DataFolder(IConfiguration config) => Path.GetFullPath(config["Instagram:PublicDirectory"] ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaroNavi", "instagram-public"));
    private readonly ImageFileIndex images = new(DataFolder(config), Types);
    internal string DirectoryPath => images.DirectoryPath;
    private string Archive => Path.Combine(DirectoryPath, "posts.json");
    internal sealed record Snapshot(InstagramPost[] Posts, BlogPost[] Items, Dictionary<string, InstagramPost> ByCode,
        Dictionary<string, InstagramMedia> Pending);
    internal volatile Snapshot Current = new([], [], [], []);
    public IReadOnlyList<InstagramPost> Posts => Current.Posts;
    private readonly ConditionalWeakTable<InstagramPost, BlogPost> projections = new();

    private void Publish(InstagramPost[] values, BlogPost[]? unchangedItems = null)
    {
        var items = unchangedItems ?? new BlogPost[values.Length];
        var codes = new Dictionary<string, InstagramPost>(values.Length, StringComparer.Ordinal);
        var pending = new Dictionary<string, InstagramMedia>(StringComparer.Ordinal);
        for (var i = 0; i < values.Length; i++)
        {
            var post = values[i];
            if (unchangedItems is null)
                items[i] = projections.GetValue(post, static p => p.ToFeed());
            codes.TryAdd(post.Shortcode, post);
            foreach (var media in post.Media)
                if (media.PendingUrl is not null) pending.TryAdd(media.FileName, media);
        }
        Current = new(values, items, codes, pending);
    }
    public volatile bool Syncing = true;
    private volatile bool discovering;
    internal bool PrioritizeFeed => discovering || Current.Pending.Values.Any(m =>
        retries.GetValueOrDefault(m.FileName) <= DateTimeOffset.UtcNow);
    private volatile HashSet<int> failed = [];
    public bool IsUnavailable(int? group) => group is null ? failed.Count > 0 : failed.Contains(group.Value);

    internal bool HasGallery(int groupId, string author)
    {
        var name = AmebloGalleryService.MatchName(author);
        return name is not null && (Accounts().Any(a => a.GroupId == groupId &&
            AmebloGalleryService.MatchName(a.Author) == name) ||
            InstagramGallery.ForProfile(Posts, groupId, name).Any());
    }

    private IEnumerable<Account> Accounts()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, slug) in GroupProfileScraper.Groups)
        {
            var group = profiles.Peek<GroupProfileDto>("group:" + slug);
            if (group is not null)
                foreach (var username in Usernames(group.SocialLinks))
                    if (seen.Add(username)) yield return new(username, id, group.Name);

            var roster = profiles.Peek<GroupMembersDto>("members:" + slug);
            if (roster is null) continue;
            foreach (var member in roster.Members)
            {
                var profile = profiles.Peek<MemberProfileDto>($"member:{slug}:{member.Slug}");
                if (profile is null) continue;
                foreach (var username in Usernames(profile.SocialLinks))
                    if (seen.Add(username)) yield return new(username, id, member.NameJa);
            }
        }
    }

    private static IEnumerable<string> Usernames(IEnumerable<GroupSocialLinkDto> links)
    {
        foreach (var link in links)
        {
            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var url) ||
                url.Host is not ("instagram.com" or "www.instagram.com" or "m.instagram.com")) continue;
            var name = url.AbsolutePath.Trim('/').TrimStart('@').ToLowerInvariant();
            if (Regex.IsMatch(name, @"\A[a-z0-9_][a-z0-9_.]{0,29}\z") &&
                name is not ("p" or "reel" or "reels" or "stories" or "explore" or "accounts"))
                yield return name;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (File.Exists(Archive))
        {
            try
            {
                var saved = await FeedStorage.ReadAsync<InstagramPost>(Archive, ct);
                if (saved.Any(p => p is null || string.IsNullOrEmpty(p.Id) ||
                    string.IsNullOrEmpty(p.Shortcode) || p.Caption is null || p.Media is not { Length: > 0 }))
                    throw new InvalidDataException("Invalid Instagram archive.");
                Publish(saved);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Cannot read Instagram archive. Leaving it untouched.");
                failed = GroupProfileScraper.Groups.Select(g => g.ArtistId).ToHashSet();
                Syncing = false;
                return;
            }
        }

        var history = Posts.DistinctBy(p => p.Id).ToDictionary(p => p.Id);
        await using var writer = new FeedWriter<InstagramPost>(Archive, logger);
        var startup = DateTimeOffset.UtcNow;
        var next = new Dictionary<string, DateTimeOffset>();
        var errors = new HashSet<string>();
        var merge = new object();
        while (!ct.IsCancellationRequested)
        {
            var accounts = Accounts().ToArray();
            var due = accounts.Where(a => next.GetValueOrDefault(a.Username) <= DateTimeOffset.UtcNow).ToArray();
            if (due.Length > 0 && !limit.Paused)
            {
                discovering = true;
                var previous = Current.ByCode;
                using var client = clients.CreateClient("InstagramPublic");
                var options = new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = ct };
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var updated = 0;
                var checkedAccounts = 0;
                var incompleteAccounts = 0;
                var added = 0;
                await Parallel.ForEachAsync(due, options, async (account, token) =>
                {
                    if (limit.Paused) return;
                    var discovered = new List<InstagramPost>();
                    var incomplete = false;
                    try
                    {
                        var (items, skipped) = await InstagramScraper.ReadAsync(client, account.Username, token);
                        incomplete = skipped != 0;
                        foreach (var item in items)
                        {
                            try
                            {
                                previous.TryGetValue(item.Shortcode, out var prior);
                                if (prior?.Id != item.Id) prior = null;
                                var media = item.Media.Select((asset, index) =>
                                    PreparePreview(asset, prior?.Media.ElementAtOrDefault(index))).ToArray();
                                discovered.Add(new(item.Id, item.Shortcode, account.GroupId, account.Author,
                                    account.Username, item.Published, item.Caption, media));
                            }
                            catch (InvalidDataException ex)
                            {
                                incomplete = true;
                                logger.LogWarning(ex, "Invalid Instagram media for {Code}", item.Shortcode);
                            }
                        }
                    }
                    catch (Exception ex) when (!token.IsCancellationRequested)
                    {
                        incomplete = true;
                        logger.LogWarning(ex, "Public Instagram feed unavailable for {Username}", account.Username);
                    }

                    // Only the merge is serialized. Publish each account without waiting for its photos.
                    lock (merge)
                    {
                        checkedAccounts++;
                        if (incomplete) incompleteAccounts++;
                        if (incomplete) errors.Add(account.Username);
                        else errors.Remove(account.Username);
                        if (!limit.Paused || discovered.Count > 0)
                            next[account.Username] = DateTimeOffset.UtcNow.AddMinutes(15);
                        var changed = false;
                        foreach (var post in discovered)
                        {
                            if (history.TryGetValue(post.Id, out var old) && old.Caption == post.Caption &&
                                old.Username == post.Username && old.Author == post.Author &&
                                old.GroupId == post.GroupId && old.Media.SequenceEqual(post.Media)) continue;
                            if (old is null) added++;
                            history[post.Id] = post;
                            changed = true;
                            updated++;
                        }
                        if (changed)
                        {
                            Publish(history.Values.OrderByDescending(p => p.Published).ToArray());
                            writer.Schedule(Current.Posts);
                        }
                    }
                });
                discovering = false;
                logger.LogInformation("Instagram: {Checked}/{Due} accounts checked, {Incomplete} incomplete, {New} new posts, {Updated} edited in {ElapsedMs:F1} ms, paused: {Paused}",
                    checkedAccounts, due.Length, incompleteAccounts, added, updated - added,
                    BackendMetrics.Sync("instagram", started), limit.Paused);
            }
            failed = accounts.Where(a => errors.Contains(a.Username)).Select(a => a.GroupId).ToHashSet();
            Syncing = accounts.Length == 0 && Posts.Count == 0 && DateTimeOffset.UtcNow - startup < TimeSpan.FromMinutes(2);
            // Preview batches are newest first. Re-check account deadlines between batches.
            var batch = Current.Pending.Values.Where(m => retries.GetValueOrDefault(m.FileName) <= DateTimeOffset.UtcNow)
                .Take(24).ToArray();
            if (limit.Paused || batch.Length == 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
                continue;
            }
            await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct },
                async (media, token) => { await EnsurePreviewAsync(media, token); });
            var finished = batch.Where(m => Find(m.FileName) is not null).Select(m => m.FileName).ToHashSet();
            if (finished.Count == 0) continue;
            foreach (var post in Posts.Where(p => p.Media.Any(m => m.PendingUrl is not null && finished.Contains(m.FileName))))
                history[post.Id] = post with { Media = post.Media.Select(m =>
                    finished.Contains(m.FileName) ? m with { PendingUrl = null } : m).ToArray() };
            // Download completion changes neither the visible feed nor its ordering.
            Publish(Posts.Select(p => history[p.Id]).ToArray(), Current.Items);
            writer.Schedule(Current.Posts);
        }
    }

    private static readonly Dictionary<string, string> Types = new()
    {
        [".jpg"] = "image/jpeg", [".webp"] = "image/webp", [".png"] = "image/png", [".avif"] = "image/avif"
    };

    public (string Path, string Type)? Find(string file) => images.Find(file);

    private InstagramMedia PreparePreview(InstagramAsset asset, InstagramMedia? prior)
    {
        if (!Uri.TryCreate(asset.Url, UriKind.Absolute, out var url) || !InstagramScraper.IsMediaUrl(url))
            throw new InvalidDataException("Unexpected Instagram media URL.");

        if (prior is not null && prior.AssetId == asset.Id && images.Lookup(prior.FileName) is not null)
        {
            BackendMetrics.Image("instagram");
            return prior.Video == asset.Video && prior.PendingUrl is null ? prior : new(prior.FileName, asset.Video, asset.Id);
        }

        // Signed query parameters rotate even if the underlying asset hasn't changed.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(asset.Id + ":" + url.AbsolutePath)));
        // Retain both the preview and its derived full-resolution cache key across URL rotations.
        if (prior is not null && key == Path.GetFileNameWithoutExtension(prior.FileName) &&
            images.Lookup(prior.FileName) is not null)
            return new(prior.FileName, asset.Video, asset.Id);
        return new(key, asset.Video, asset.Id, CachedImage(key) is null ? url : null);
    }

    internal async Task EnsurePreviewAsync(InstagramMedia media, CancellationToken ct)
    {
        var key = media.FileName;
        var gate = previewLocks[(key.GetHashCode() & int.MaxValue) % previewLocks.Length];
        await gate.WaitAsync(ct);
        try
        {
            if (limit.Paused || retries.GetValueOrDefault(key) > DateTimeOffset.UtcNow) return;
            if (CachedImage(key) is not null) return;
            await previewSlots.WaitAsync(ct);
            try
            {
                if (media.PendingUrl is not { IsAbsoluteUri: true } url || !InstagramScraper.IsMediaUrl(url) ||
                    !Regex.IsMatch(key, @"\A[A-F0-9]{64}\z")) throw new InvalidDataException();
                using var client = clients.CreateClient("InstagramPublic");
                await StoreImageAsync(client, url, key, ct);
                retries.TryRemove(key, out _);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                if (!limit.Paused) retries[key] = DateTimeOffset.UtcNow.AddMinutes(15);
                logger.LogWarning("Instagram preview unavailable for {Id} ({Reason})", media.AssetId, ex.GetType().Name);
            }
            finally { previewSlots.Release(); }
        }
        finally { gate.Release(); }
    }

    internal string? CachedImage(string key) => images.Lookup(key)?.Name;

    internal async Task<string> StoreImageAsync(HttpClient client, Uri url, string key, CancellationToken ct)
    {
        if (CachedImage(key) is { } cached) return cached;

        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != System.Net.HttpStatusCode.OK)
            throw new InvalidDataException("Incomplete Instagram image.");
        var extension = Types.FirstOrDefault(t => t.Value == response.Content.Headers.ContentType?.MediaType).Key;
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        if (extension is null || bytes.Length == 0) throw new InvalidDataException("Invalid Instagram image.");
        var folder = Directory.CreateDirectory(Path.Combine(DirectoryPath, "images"));
        var file = key + extension;
        var path = Path.Combine(folder.FullName, file);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, ct);
            File.Move(temp, path, true);
            images.Register(file);
            BackendMetrics.Image("instagram", bytes.Length);
        }
        finally { File.Delete(temp); }
        return file;
    }
}
