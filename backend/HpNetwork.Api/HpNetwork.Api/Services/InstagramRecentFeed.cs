using System.Diagnostics;

namespace HpNetwork.Api.Services;

// Only metadata for the last three days. No file downloads or persistent history.
public sealed class InstagramRecentFeed(InstagramPublicFeed instagram, InstagramFeedService legacy,
    InstagramRateLimit limit, ProfileCache profiles, IConfiguration config,
    ILogger<InstagramRecentFeed> logger) : BackgroundService
{
    private sealed class AccountState(InstagramAccount account)
    {
        internal readonly InstagramAccount Account = account;
        internal InstagramPost[] Posts = [];
        internal DateTimeOffset Next, Expires, Priority;
        internal DateTimeOffset CoveredSince = DateTimeOffset.MaxValue;
        internal bool Busy, RecentLoaded, Expanded, Failed;
    }

    internal sealed record Snapshot(InstagramPost[] Posts, bool Pending, bool Failed, bool HasAccounts,
        DateTimeOffset CoveredSince);
    private readonly Lock gate = new();
    private readonly TimeSpan interval = TimeSpan.FromMinutes(Math.Clamp(config.GetValue("Instagram:CacheMinutes", 10), 1, 60));
    private readonly int concurrency = Math.Clamp(config.GetValue("Instagram:ParallelAccounts", 4), 1, 8);
    private AccountState[] states = [];
    private InstagramAccount[] catalog = [];
    private InstagramPost[]? snapshot;

    internal Snapshot Read(int? groupId, string? author)
    {
        var key = AmebloGalleryService.MatchName(author);
        lock (gate)
        {
            var selected = states.Where(s => (groupId == null || s.Account.GroupId == groupId) &&
                (key == null || AmebloGalleryService.MatchName(s.Account.Author) == key)).ToArray();
            var now = DateTimeOffset.UtcNow;
            if (groupId != null || key != null)
                foreach (var s in selected) s.Priority = now.AddMinutes(1);
            if (snapshot is null)
                snapshot = InstagramPost.Restore(states.SelectMany(s => s.Posts), catalog);

            var discovering = profiles.Discovering || catalog.Length == 0;
            var loading = discovering || selected.Any(s => !s.Expanded);
            var covered = discovering || selected.Length == 0 ? DateTimeOffset.MaxValue :
                selected.Max(s => s.CoveredSince);
            return new(snapshot, loading && !limit.Paused, selected.Any(s => s.Failed) || loading && limit.Paused,
                selected.Length != 0, covered);
        }
    }

    private void UpdateCatalog()
    {
        var accounts = instagram.Accounts().ToArray();
        var now = DateTimeOffset.UtcNow;
        lock (gate)
        {
            if (!catalog.SequenceEqual(accounts))
            {
                var prior = states.ToDictionary(s => s.Account);
                catalog = accounts;
                states = accounts.Select(a => prior.TryGetValue(a, out var old) ? old : new AccountState(a)).ToArray();
                snapshot = null;
            }
            foreach (var s in states)
            {
                if (s.Expires != default && s.Expires <= now)
                {
                    s.Posts = [];
                    s.Expires = default;
                    s.CoveredSince = DateTimeOffset.MaxValue;
                    snapshot = null;
                }
                if (s.Expanded && s.Next <= now && !limit.Paused)
                    s.RecentLoaded = s.Expanded = false;
            }
        }
    }

    private AccountState? Take()
    {
        lock (gate)
        {
            if (limit.Paused) return null;
            var now = DateTimeOffset.UtcNow;
            var state = states.Where(s => !s.Busy && !s.Expanded)
                .OrderByDescending(s => s.Priority > now)
                .ThenBy(s => s.RecentLoaded)
                .FirstOrDefault();
            if (state != null) state.Busy = true;
            return state;
        }
    }

    private async Task DrainAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && Take() is { } state)
        {
            var started = Stopwatch.GetTimestamp();
            var expand = state.RecentLoaded;
            var from = DateTimeOffset.UtcNow.AddHours(expand ? -72 : -24);
            var failed = true;
            var covered = DateTimeOffset.MaxValue;
            InstagramPost[] posts = [];
            try
            {
                (posts, failed, covered) = await instagram.PreloadAsync(state.Account, from, expand, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Instagram preload failed ({Type})", ex.GetType().Name);
            }
            var now = DateTimeOffset.UtcNow;
            lock (gate)
            {
                // Never clear a usable snapshot halfway through a refresh or on a transient failure.
                if (!failed || posts.Length > 0)
                {
                    var previous = state.Posts.Where(p => p.Published >= now.AddHours(-72) && (failed || !expand));
                    state.Posts = posts.Concat(previous).DistinctBy(p => p.Id).ToArray();
                    if (!failed || state.Expires <= now) state.Expires = now + interval * 3;
                    if (!failed && (expand || covered < state.CoveredSince)) state.CoveredSince = covered;
                    snapshot = null;
                }
                state.Failed = failed;
                state.RecentLoaded = true;
                state.Busy = false;
                state.Expanded = expand || failed;
                state.Next = now + (failed ? TimeSpan.FromMinutes(1) : interval);
            }
            BackendMetrics.InstagramQuery(expand ? "preload72" : "preload24", failed ? "partial" : "ok", started);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                UpdateCatalog();
                var workers = Enumerable.Range(0, concurrency).Select(_ => DrainAsync(ct));
                await Task.WhenAll(workers.Append(legacy.RefreshAsync(ct)));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Instagram preload interrupted");
            }
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }
}
