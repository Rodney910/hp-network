using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Xml.Linq;
using HtmlAgilityPack;

namespace HpNetwork.Api.Services;

// Only retain the current RSS window for each configured blog, never the entire HTML history.
internal sealed class AmebloRss
{
    private sealed record Preview(string Description, string Excerpt);
    private sealed record Window(EntityTagHeaderValue? Tag, DateTimeOffset? Modified,
        Dictionary<string, Preview> Previews, BlogPost[] Posts);
    private readonly ConcurrentDictionary<string, Window> windows = new();

    internal async Task<IReadOnlyList<BlogPost>> ReadAsync(HttpClient client, string blog, int groupId, CancellationToken ct)
    {
        windows.TryGetValue(blog, out var previous);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://rssblog.ameba.jp/{blog}/rss20.xml");
        if (previous?.Tag is { } tag) request.Headers.IfNoneMatch.Add(tag);
        request.Headers.IfModifiedSince = previous?.Modified;
        using var response = await client.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotModified && previous is not null) return previous.Posts;
        response.EnsureSuccessStatusCode();
        var xml = await response.Content.ReadAsStringAsync(ct);
        var channel = XDocument.Parse(xml).Root?.Element("channel")
            ?? throw new InvalidDataException("Missing RSS channel.");
        var entries = new List<BlogPost>();
        var previews = new Dictionary<string, Preview>(StringComparer.Ordinal);
        foreach (var item in channel.Elements("item"))
        {
            var url = (string?)item.Element("link");
            var title = ((string?)item.Element("title"))?.Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.Host != "ameblo.jp" || !uri.AbsolutePath.StartsWith($"/{blog}/entry-", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(title) || !DateTimeOffset.TryParse((string?)item.Element("pubDate"),
                    CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var published)) continue;

            var key = uri.GetLeftPart(UriPartial.Path);
            var description = (string?)item.Element("description") ?? "";
            var preview = previous?.Previews.GetValueOrDefault(key);
            if (preview is null || preview.Description != description)
                preview = new(description, Excerpt(description));
            previews[key] = preview;
            entries.Add(new(key, title, null, published, preview.Excerpt, null, groupId));
        }
        if (entries.Count == 0) throw new InvalidDataException("No valid entries in the Ameblo feed.");
        var window = new Window(response.Headers.ETag, response.Content.Headers.LastModified, previews, entries.ToArray());
        windows[blog] = window;
        return window.Posts;
    }

    private static string Excerpt(string description)
    {
        var body = new HtmlDocument();
        body.LoadHtml(description);
        foreach (var footer in body.DocumentNode.SelectNodes("//a|//p[contains(.,'著作権保護')]")?.ToArray() ?? [])
            footer.Remove();
        var excerpt = HtmlEntity.DeEntitize(body.DocumentNode.InnerText).Trim().TrimStart('\uFEFF');
        return FeedText.Preview(excerpt, 150);
    }
}
