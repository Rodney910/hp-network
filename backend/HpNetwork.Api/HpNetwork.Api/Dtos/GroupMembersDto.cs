namespace HpNetwork.Api.Dtos;

public sealed record GroupMembersDto(
    int ArtistId,
    string Slug,
    IReadOnlyList<MemberPreviewDto> Members);

public sealed record MemberPreviewDto(
    string Slug,
    string NameJa,
    string NameEn,
    string? Role,
    string? PhotoUrl,
    string SourceUrl);
