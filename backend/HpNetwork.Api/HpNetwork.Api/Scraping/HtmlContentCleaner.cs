using HtmlAgilityPack;

namespace HpNetwork.Api.Scraping;

internal static class HtmlContentCleaner
{
    private const string Origin = "https://helloproject.com";
    private static readonly HashSet<string> GlobalAllowedAttributes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "class",
            "id",
            "title",
            "role",
            "aria-label",
            "aria-hidden"
        };

    public static string CleanInnerHtml(HtmlNode node)
    {
        var clone = node.Clone();
        CleanNode(clone);
        return clone.InnerHtml.Trim();
    }

    public static string CleanOuterHtml(HtmlNode node)
    {
        var clone = node.Clone();
        CleanNode(clone);
        return clone.OuterHtml.Trim();
    }

    private static void CleanNode(HtmlNode root)
    {
        var unsafeNodes = root.SelectNodes(
            ".//base|.//button|.//embed|.//form|.//iframe|.//input|.//link|" +
            ".//meta|.//noscript|.//object|.//script|.//select|.//style|" +
            ".//template|.//textarea");

        if (unsafeNodes is not null)
        {
            foreach (var unsafeNode in unsafeNodes)
                unsafeNode.Remove();
        }

        foreach (var node in root.DescendantsAndSelf())
        {
            foreach (var attribute in node.Attributes.ToList())
            {
                if (!IsAllowedAttribute(node, attribute.Name))
                    node.Attributes.Remove(attribute);
            }

            NormalizeUrl(node, "href");
            NormalizeUrl(node, "src");
            NormalizeUrl(node, "poster");

            if (node.Name.Equals("a", StringComparison.OrdinalIgnoreCase) &&
                node.Attributes["href"] is not null &&
                !node.Attributes["href"].Value.StartsWith('#'))
            {
                node.SetAttributeValue("target", "_blank");
                node.SetAttributeValue("rel", "noopener noreferrer");
            }
        }
    }

    private static bool IsAllowedAttribute(HtmlNode node, string attributeName)
    {
        if (GlobalAllowedAttributes.Contains(attributeName))
            return true;

        if (node.Name.Equals("a", StringComparison.OrdinalIgnoreCase))
            return attributeName is "href" or "target" or "rel";

        if (node.Name.Equals("img", StringComparison.OrdinalIgnoreCase))
        {
            return attributeName is
                "src" or "alt" or "width" or "height" or "loading" or "poster";
        }

        if (node.Name is "td" or "th")
            return attributeName is "colspan" or "rowspan" or "scope";

        return false;
    }

    private static void NormalizeUrl(HtmlNode node, string attributeName)
    {
        var attribute = node.Attributes[attributeName];
        if (attribute is null || string.IsNullOrWhiteSpace(attribute.Value))
            return;

        var value = HtmlEntity.DeEntitize(attribute.Value).Trim();
        if (value.StartsWith('#'))
            return;

        if (Uri.TryCreate(value, UriKind.Absolute, out var absolute))
        {
            var allowedScheme = attributeName == "href"
                ? absolute.Scheme is "http" or "https" or "mailto" or "tel"
                : absolute.Scheme is "http" or "https";

            if (!allowedScheme)
                node.Attributes.Remove(attribute);

            return;
        }

        attribute.Value = $"{Origin}/{value.TrimStart('/')}";
    }
}
