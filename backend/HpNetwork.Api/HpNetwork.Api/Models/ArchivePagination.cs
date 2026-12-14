namespace HpNetwork.Api.Models;

internal static class ArchivePagination
{
    public const int MaxPage = 1000;
    public const int MaxPageSize = 100;

    public static string? Validate(int page, int pageSize)
    {
        if (page is < 1 or > MaxPage)
            return $"Page must be between 1 and {MaxPage}.";
        if (pageSize is < 1 or > MaxPageSize)
            return $"PageSize must be between 1 and {MaxPageSize}.";
        return null;
    }
}
