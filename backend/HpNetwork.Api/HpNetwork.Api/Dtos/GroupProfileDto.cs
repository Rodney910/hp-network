namespace HpNetwork.Api.Dtos;

public sealed record GroupProfileDto(
    int ArtistId,
    string Slug,
    string Name,
    string Description,
    string LogoUrl,
    IReadOnlyList<string> PhotoUrls,
    IReadOnlyList<GroupSocialLinkDto> SocialLinks,
    string SourceUrl)
{
    public IReadOnlyDictionary<string, string>? ImageVersions { get; init; }
}

public sealed record GroupSocialLinkDto(string Platform, string Url);

public sealed record GroupProfilesDto(
    IReadOnlyList<GroupProfileDto> Groups,
    IReadOnlyList<string> UnavailableGroups);
