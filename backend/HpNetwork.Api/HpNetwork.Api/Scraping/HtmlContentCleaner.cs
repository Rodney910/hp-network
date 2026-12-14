using Ganss.Xss;
using HtmlAgilityPack;

namespace HpNetwork.Api.Scraping;

internal static class HtmlContentCleaner
{
    private static readonly Uri Origin = new("https://helloproject.com/");
    private static readonly HtmlSanitizer Official = CreateOfficialSanitizer();

    private static HtmlSanitizer CreateOfficialSanitizer()
    {
        var options = ArticleOptions();
        options.AllowedTags.UnionWith([
            "a", "abbr", "address", "article", "aside", "b", "blockquote", "br", "caption", "center",
            "cite", "code", "dd", "del", "details", "div", "dl", "dt", "em", "figcaption", "figure",
            "footer", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr", "i", "img", "ins",
            "label", "li", "main", "mark", "ol", "p", "picture", "pre", "q", "rp", "rt", "ruby",
            "s", "section", "small", "span", "strong", "sub", "summary", "sup", "table", "tbody",
            "td", "tfoot", "th", "thead", "time", "tr", "u", "ul", "wbr"
        ]);
        options.AllowedAttributes.UnionWith(["class", "id", "title", "role", "aria-label", "aria-hidden", "scope"]);
        options.AllowedClasses.UnionWith([
            "articleContent", "articleContent__buttonGroup", "articleContent__box", "ticketContainer__listItem",
            "ToggleContainer", "ReleaseEdition", "ReleaseEdition__image", "ReleaseEdition__cover",
            "ReleaseEdition__content", "ReleaseEdition__discs", "ReleaseEdition__headline", "TrackList",
            "TrackList__head", "TrackListItem", "TrackListItem__duration", "TrackListItem__notes",
            "Checkbox", "DisclosureControl"
        ]);
        return new HtmlSanitizer(options);
    }

    internal static HtmlSanitizerOptions ArticleOptions()
    {
        var options = HtmlSanitizerOptions.Empty();
        options.AllowedSchemes.UnionWith(["http", "https", "mailto", "tel"]);
        options.UriAttributes.UnionWith(["href", "src"]);
        options.AllowedAttributes.UnionWith([
            "href", "target", "rel", "src", "alt", "width", "height", "loading", "colspan", "rowspan"
        ]);
        return options;
    }

    public static string CleanInnerHtml(HtmlNode node) => Clean(node, includeRoot: false);
    public static string CleanOuterHtml(HtmlNode node) => Clean(node, includeRoot: true);

    private static string Clean(HtmlNode node, bool includeRoot)
    {
        var root = node.Clone();
        foreach (var element in root.DescendantsAndSelf())
        {
            if (element.NodeType != HtmlNodeType.Element) continue;

            element.Attributes.Remove("target");
            element.Attributes.Remove("rel");
            if (element.Name != "a") element.Attributes.Remove("href");
            if (element.Name != "img") element.Attributes.Remove("src");

            if (element.Name == "a") NormalizeUrl(element, "href");
            if (element.Name == "img") NormalizeUrl(element, "src");
        }

        return Official.Sanitize(includeRoot ? root.OuterHtml : root.InnerHtml).Trim();
    }

    private static void NormalizeUrl(HtmlNode element, string attribute)
    {
        var value = HtmlEntity.DeEntitize(element.GetAttributeValue(attribute, "")).Trim();
        if (attribute == "href" && value.StartsWith('#')) return;

        if (value.Length == 0 || !Uri.TryCreate(Origin, value, out var url) ||
            !IsAllowedScheme(attribute, url.Scheme))
        {
            element.Attributes.Remove(attribute);
            return;
        }

        element.SetAttributeValue(attribute, url.AbsoluteUri);
        if (attribute == "href")
        {
            element.SetAttributeValue("target", "_blank");
            element.SetAttributeValue("rel", "noopener noreferrer");
        }
    }

    private static bool IsAllowedScheme(string attribute, string scheme) =>
        scheme is "http" or "https" || (attribute == "href" && scheme is "mailto" or "tel");
}
