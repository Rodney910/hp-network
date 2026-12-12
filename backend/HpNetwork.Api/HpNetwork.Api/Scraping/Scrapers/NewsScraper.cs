using System.Globalization;
using HtmlAgilityPack;
using HpNetwork.Api.Dtos;

namespace HpNetwork.Api.Scraping.Scrapers;

/// <summary>
/// Parses only the article body that is not available in the JSON archive.
/// </summary>
public sealed class NewsScraper
{
    private readonly HttpClient _http;

    public NewsScraper(HttpClient http)
    {
        _http = http;
    }

    public async Task<NewsDetailDto?> ScrapeNewsDetailAsync(
        string id,
        CancellationToken ct)
    {
        using var response = await _http.GetAsync($"/news/{Uri.EscapeDataString(id)}/", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync(ct);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var header = doc.DocumentNode.SelectSingleNode(
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' NewsHeader ')]");
        var content = doc.DocumentNode.SelectSingleNode(
            "//main[contains(concat(' ', normalize-space(@class), ' '), ' articleContent--minHeight ')]");

        if (header is null || content is null)
            return null;

        var title = GetText(header, ".//*[contains(@class,'NewsHeader__title')]");
        var dateText = GetText(header, ".//*[contains(@class,'NewsHeader__date')]");
        var type = GetText(header, ".//*[contains(@class,'StatusLabel--category')]");

        if (!type.Equals("NEWS", StringComparison.OrdinalIgnoreCase))
            return null;

        var tags = header
            .SelectNodes(".//*[contains(@class,'TagList__tag')]")?
            .Select(node => HtmlEntity.DeEntitize(node.InnerText).Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct()
            .ToList() ?? [];

        return new NewsDetailDto
        {
            Id = id,
            Title = title,
            Date = ParseDate(dateText),
            Category = tags,
            ContentHtml = HtmlContentCleaner.CleanInnerHtml(content),
            ExternalUrl = $"https://helloproject.com/news/{id}/"
        };
    }

    private static string GetText(HtmlNode root, string xpath) =>
        HtmlEntity.DeEntitize(root.SelectSingleNode(xpath)?.InnerText ?? "").Trim();

    private static DateTime ParseDate(string value) =>
        DateTime.TryParseExact(
            value,
            ["yyyy.M.d", "yyyy.MM.dd"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date)
            ? date
            : DateTime.MinValue;
}
