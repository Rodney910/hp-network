using HpNetwork.Api.Enums;

namespace HpNetwork.Api.Models
{
    public class ReleaseSearchFilters
    {
        // Compatibilidad con el modo anterior. New Release ahora también se
        // devuelve como agrupación independiente y comparte todos los filtros.
        public bool NewOnly { get; set; } = false;

        // Filtros combinables (si NewOnly = false)
        public string? Genre { get; set; }     // single, album, movie, distribution, photographs, books, (vacío = todos)
        public int? Year { get; set; }         // 1998..2026
        public IReadOnlyCollection<int> GroupIds { get; set; } = [];
        public IReadOnlyCollection<int> ReleaseNameIds { get; set; } = [];
        public string? Artist { get; set; }    // Compatibilidad con el filtro textual anterior
        public string? Query { get; set; }     // palabra clave

        // Paginación y orden
        public int Page { get; set; } = 1;     // p
        public int PageSize { get; set; } = 100;
        public ReleaseSort Sort { get; set; } = ReleaseSort.Desc; // s=1/2
    }
}
