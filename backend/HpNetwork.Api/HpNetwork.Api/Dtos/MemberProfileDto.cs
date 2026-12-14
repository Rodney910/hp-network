namespace HpNetwork.Api.Dtos;

public sealed record MemberProfileDto(
    int ArtistId,
    string GroupSlug,
    string Slug,
    string NameJa,
    string NameEn,
    string? NameKana,
    string? Role,
    string? PortraitUrl,
    string SourceUrl,
    DateOnly? BirthDate,
    IReadOnlyList<DateOnly> JoinDates,
    MemberColorDto? Color,
    IReadOnlyList<MemberProfileFieldDto> Details,
    IReadOnlyList<MemberProfilePhotoDto> Photos,
    IReadOnlyList<GroupSocialLinkDto> SocialLinks)
{
    public IReadOnlyDictionary<string, string>? ImageVersions { get; init; }
}

public sealed record MemberColorDto(string Name, string? Hex);

public sealed record MemberProfileFieldDto(string Label, string Value);

public sealed record MemberProfilePhotoDto(string Url, int? Width, int? Height);
