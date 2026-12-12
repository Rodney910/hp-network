namespace HpNetwork.Api.Dtos;

public sealed record AmebloPostDetailDto(string Blog, string EntryId, int GroupId, string Title, string? Author,
    DateTimeOffset? Published, string ContentHtml, IReadOnlyList<AmebloPostPhotoDto> Photos);

public sealed record AmebloPostPhotoDto(int Index, string OriginalUrl);
