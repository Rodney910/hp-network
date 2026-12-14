using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Scrapers;

namespace HpNetwork.Api.Services;

public sealed class ProfileSyncService(IServiceScopeFactory scopes, ProfileImages images, ProfileCache profiles,
    ILogger<ProfileSyncService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        profiles.Discovering = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await RefreshAsync(scope.ServiceProvider.GetRequiredService<ProfileCatalog>(), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not synchronize profiles");
            }
            profiles.Discovering = false;
            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }

    private async Task RefreshAsync(ProfileCatalog catalog, CancellationToken ct)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var groups = 0;
        var profiles = 0;
        var options = new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct };
        var rosters = new System.Collections.Concurrent.ConcurrentBag<GroupMembersDto>();
        var groupImages = new System.Collections.Concurrent.ConcurrentDictionary<string, TimeSpan>();
        var photoInterval = TimeSpan.FromHours(6);

        await Parallel.ForEachAsync(GroupProfileScraper.Groups, options, async (group, token) =>
        {
            var profile = await TryReadAsync(() => catalog.GroupAsync(group.ArtistId, group.Slug, token, refresh: true), token);
            if (profile is not null)
            {
                Interlocked.Increment(ref groups);
                groupImages[profile.LogoUrl] = TimeSpan.FromHours(24);
                foreach (var url in profile.PhotoUrls) groupImages[url] = photoInterval;
            }
            var roster = await TryReadAsync(() => catalog.MembersAsync(group.ArtistId, group.Slug, token, refresh: true), token);
            if (roster is not null) rosters.Add(roster);
        });

        await Parallel.ForEachAsync(groupImages, options, async (image, token) =>
            await RefreshImageAsync(image.Key, image.Value, token));

        var members = rosters.SelectMany(roster => roster.Members.Select(member => (roster, member)));
        await Parallel.ForEachAsync(members, options, async (item, token) =>
        {
            var (roster, member) = item;
            if (member.PhotoUrl is not null) await RefreshImageAsync(member.PhotoUrl, photoInterval, token);
            var profile = await TryReadAsync(() => catalog.MemberAsync(roster.ArtistId, roster.Slug, member,
                token, refresh: true), token);
            if (profile is null) return;
            Interlocked.Increment(ref profiles);
            foreach (var photo in profile.Photos)
                await RefreshImageAsync(photo.Url, photoInterval, token);
        });
        logger.LogInformation("Profiles: {Groups} groups, {Rosters} rosters, {Members} member profiles available in {ElapsedMs:F1} ms",
            groups, rosters.Count, profiles, BackendMetrics.Sync("profiles", started));
    }

    private async Task<T?> TryReadAsync<T>(Func<Task<T>> read, CancellationToken ct) where T : class
    {
        try
        {
            return await read();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not synchronize official profile data");
            return null;
        }
    }

    private async Task RefreshImageAsync(string url, TimeSpan interval, CancellationToken ct)
    {
        try
        {
            await images.RefreshAsync(url, interval, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not synchronize profile image {Url}", url);
        }
    }
}
