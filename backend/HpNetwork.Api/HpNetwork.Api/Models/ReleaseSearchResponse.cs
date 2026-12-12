using HpNetwork.Api.Dtos;

namespace HpNetwork.Api.Models
{
    public class ReleaseSearchResponse
    {
        public List<ReleaseItemDto> NewReleases { get; set; } = new();
        public List<ReleaseItemDto> Items { get; set; } = new();
        public int Page { get; set; }
        public int PageSize { get; set; }
        public bool HasNextPage { get; set; }
        public IReadOnlyList<int> AvailableYears { get; set; } = Array.Empty<int>();
    }
}
