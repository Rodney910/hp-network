using HtmlAgilityPack;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Services;

namespace HpNetwork.Api.Scraping.Scrapers;

/// <summary>
/// Parses release editions, track lists and metadata that are not in the JSON archive.
/// </summary>
public sealed class ReleaseScraper
{
    private readonly HttpClient _http;

    public ReleaseScraper(HttpClient http)
    {
        _http = http;
    }

    public async Task<ReleaseDetailDto?> ScrapeReleaseDetailAsync(
        string id,
        CancellationToken ct)
    {
        using var response = await _http.GetAsync($"/release/{Uri.EscapeDataString(id)}/", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync(ct);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var head = doc.DocumentNode.SelectSingleNode(
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' ReleaseHead ')]");
        if (head is null)
            return null;

        var artistText = GetText(
            head,
            ".//*[contains(@class,'ReleaseHead__mainName')]/following-sibling::div[1]");

        return new ReleaseDetailDto
        {
            Id = id,
            Title = GetText(head, ".//*[contains(@class,'ReleaseHead__mainName')]"),
            Category = SplitArtists(artistText),
            Images = ParseImages(head),
            Meta = ParseMeta(head),
            ContentHtml = ParseVariableContent(doc),
            ExternalUrl = $"https://helloproject.com/release/{id}/"
        };
    }

    private static List<ReleaseImageDto> ParseImages(HtmlNode head)
    {
        var images = head.SelectNodes(
            ".//*[contains(@class,'ReleaseItemGallery__slide')]");

        if (images is null)
            return [];

        return images
            .Select(slide =>
            {
                var image = slide.SelectSingleNode(".//img[@src]");
                if (image is null)
                    return null;

                var source = HelloProjectMapping.ToAbsoluteUrl(
                    image.GetAttributeValue("src", ""));

                return new ReleaseImageDto
                {
                    ThumbnailUrl = source,
                    FullImageUrl = source,
                    Caption = GetText(slide, ".//*[contains(@class,'ReleaseItemGallery__name')]")
                };
            })
            .Where(image => image is not null)
            .Cast<ReleaseImageDto>()
            .ToList();
    }

    private static List<ReleaseMetaRowDto> ParseMeta(HtmlNode head)
    {
        var rows = head.SelectNodes(
            ".//*[contains(@class,'ReleaseHead__mainDetails')]//dl");

        if (rows is null)
            return [];

        return rows
            .Select(row => new ReleaseMetaRowDto
            {
                Label = GetText(row, ".//dt").TrimEnd(':', '：', ' '),
                Value = GetText(row, ".//dd")
            })
            .Where(row => !string.IsNullOrWhiteSpace(row.Label))
            .ToList();
    }

    private static string ParseVariableContent(HtmlDocument doc)
    {
        var parts = new List<string>();
        var description = doc.DocumentNode.SelectSingleNode(
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' ReleaseHead__description ')]");

        if (description is not null)
            parts.Add(HtmlContentCleaner.CleanOuterHtml(description));

        var editions = doc.DocumentNode.SelectNodes(
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' ReleaseEdition ')]");

        if (editions is not null)
            parts.AddRange(editions.Select(HtmlContentCleaner.CleanOuterHtml));

        return string.Join(Environment.NewLine, parts);
    }

    private static List<string> SplitArtists(string value) =>
        value
            .Split(['、', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct()
            .ToList();

    private static string GetText(HtmlNode root, string xpath) =>
        HtmlEntity.DeEntitize(root.SelectSingleNode(xpath)?.InnerText ?? "").Trim();
}
