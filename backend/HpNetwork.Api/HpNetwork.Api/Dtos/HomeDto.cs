namespace HpNetwork.Api.Dtos
{
    public class HomeDto
    {
        public List<NewsItemDto> News { get; set; } = new();
        public List<EventItemDto> Events { get; set; } = new();
        public List<ReleaseItemDto> Releases { get; set; } = new();
    }
}
