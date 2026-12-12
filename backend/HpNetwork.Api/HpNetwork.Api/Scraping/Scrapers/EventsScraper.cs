using HtmlAgilityPack;
using HpNetwork.Api.Dtos;

namespace HpNetwork.Api.Scraping.Scrapers;

/// <summary>
/// Parses only event detail content. Event listings come from the schedule JSON.
/// </summary>
public sealed class EventsScraper
{
    private readonly HttpClient _http;

    public EventsScraper(HttpClient http)
    {
        _http = http;
    }

    public async Task<EventDetailDto?> ScrapeEventDetailAsync(
        string id,
        CancellationToken ct)
    {
        using var response = await _http.GetAsync($"/event/{Uri.EscapeDataString(id)}/", ct);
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

        var tags = header
            .SelectNodes(".//*[contains(@class,'TagList__tag')]")?
            .Select(node => HtmlEntity.DeEntitize(node.InnerText).Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct()
            .ToList() ?? [];

        return new EventDetailDto
        {
            Id = id,
            Title = GetText(header, ".//*[contains(@class,'NewsHeader__title')]"),
            DateText = GetText(header, ".//*[contains(@class,'NewsHeader__date')]"),
            EventType = GetText(header, ".//*[contains(@class,'StatusLabel--category')]"),
            Category = tags,
            ArtistKey = tags.Select(value => value.ToLowerInvariant()).ToList(),
            ContentHtml = HtmlContentCleaner.CleanInnerHtml(content),
            ExternalUrl = $"https://helloproject.com/event/{id}/"
        };
    }

    private static string GetText(HtmlNode root, string xpath) =>
        HtmlEntity.DeEntitize(root.SelectSingleNode(xpath)?.InnerText ?? "").Trim();
}
