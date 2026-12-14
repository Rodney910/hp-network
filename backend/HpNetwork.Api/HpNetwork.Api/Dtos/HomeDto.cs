namespace HpNetwork.Api.Dtos
{
    public class HomeDto
    {
        public List<string> Unavailable { get; } = new();
        public List<NewsItemDto> News { get; set; } = new();
        public List<ScheduleItemDto> Events { get; set; } = new();
        public List<ReleaseItemDto> Releases { get; set; } = new();
    }
}
