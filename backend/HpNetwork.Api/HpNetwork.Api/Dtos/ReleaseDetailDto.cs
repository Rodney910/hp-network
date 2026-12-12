namespace HpNetwork.Api.Dtos
{
    public class ReleaseDetailDto
    {
        public string Id { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        // Sigue siendo artista, pero mantenemos continuidad con el resto del sistema
        public List<string> Category { get; set; } = new();

        public List<ReleaseImageDto> Images { get; set; } = new();

        // Tabla #typeA completa como pares label/value
        public List<ReleaseMetaRowDto> Meta { get; set; } = new();

        // Todo lo que sea variable (ediciones, tracklists, tablas typeB, caution, etc.)
        public string ContentHtml { get; set; } = string.Empty;

        public string ExternalUrl { get; set; } = string.Empty;
    }
}
