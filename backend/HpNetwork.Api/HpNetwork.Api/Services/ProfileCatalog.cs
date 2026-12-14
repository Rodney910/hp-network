using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Scrapers;

namespace HpNetwork.Api.Services;

public sealed class ProfileCatalog(ProfileCache cache, GroupProfileScraper scraper)
{
    private static readonly TimeSpan ProfileInterval = TimeSpan.FromHours(6);

    public Task<GroupProfileDto> GroupAsync(int artistId, string slug, CancellationToken ct, bool refresh = false) =>
        cache.GetAsync<GroupProfileDto>("group:" + slug, ProfileInterval, refresh,
            _ => scraper.ReadAsync(artistId, slug, ct), ct);

    public Task<GroupMembersDto> MembersAsync(int artistId, string slug, CancellationToken ct, bool refresh = false) =>
        cache.GetAsync<GroupMembersDto>("members:" + slug, TimeSpan.FromHours(1), refresh,
            _ => scraper.ReadMembersAsync(artistId, slug, ct), ct);

    public Task<MemberProfileDto> MemberAsync(int artistId, string slug, MemberPreviewDto member,
        CancellationToken ct, bool refresh = false) =>
        cache.GetAsync<MemberProfileDto>($"member:{slug}:{member.Slug}", ProfileInterval, refresh,
            _ => scraper.ReadMemberAsync(artistId, slug, member, ct), ct);
}
