using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Ganss.Xss;
using HtmlAgilityPack;

namespace HpNetwork.Api.Scraping;

internal static class AmebloArticleHtml
{
    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal)
    {
        "a", "article", "b", "blockquote", "br", "caption", "center", "code", "dd", "del", "div", "dl", "dt",
        "em", "figcaption", "figure", "font", "h1", "h2", "h3", "h4", "h5", "h6", "hr", "i", "img", "ins",
        "li", "ol", "p", "pre", "rp", "rt", "ruby", "s", "small", "span", "strong", "sub", "sup", "table",
        "tbody", "td", "th", "thead", "tr", "u", "ul"
    };
    private static readonly HashSet<string> Discarded = new(StringComparer.Ordinal)
    {
        "embed", "iframe", "math", "noscript", "object", "script", "style", "svg", "template", "textarea"
    };
    private static readonly HashSet<string> StyleProperties = new(StringComparer.Ordinal)
    {
        "background-color", "color", "font-family", "font-size", "font-style", "font-weight", "line-height",
        "text-align", "text-decoration", "vertical-align", "white-space"
    };
    private static readonly Regex PlainStyle = new(@"\A[\p{L}\p{M}0-9#.,%+ '""-]{1,160}\z");
    private static readonly Regex FunctionalColor = new(@"\A(?:rgba?|hsla?)\([0-9.,% /+-]{1,64}\)\z", RegexOptions.IgnoreCase);
    private static readonly Regex YouTubeId = new(@"\A[A-Za-z0-9_-]{11}\z");
    private static readonly Regex InstagramId = new(@"\A[A-Za-z0-9_-]{1,64}\z");

    private sealed record Media(string Platform, string Url, string Player, string? Thumbnail);

    private static readonly HtmlSanitizer Sanitizer = CreateSanitizer();

    private static HtmlSanitizer CreateSanitizer()
    {
        var options = HtmlContentCleaner.ArticleOptions();
        options.AllowedTags.UnionWith(Elements);
        options.AllowedCssProperties.UnionWith(StyleProperties);
        options.AllowedAttributes.UnionWith([
            "style", "color", "size", "face", "referrerpolicy", "data-photo-index",
            "data-ameblo-media", "data-url", "data-player", "data-thumbnail", "data-title"
        ]);
        options.UriAttributes.UnionWith(["data-url", "data-player", "data-thumbnail"]);
        return new HtmlSanitizer(options);
    }

    public static string Clean(HtmlNode body, Uri origin, Func<HtmlNode, (int Index, string Original)?> findPhoto)
    {
        var html = new StringBuilder();
        foreach (var child in body.ChildNodes) Write(child, html, origin, findPhoto, 0);
        return Sanitizer.Sanitize(html.ToString()).Trim();
    }

    private static void Write(HtmlNode node, StringBuilder html, Uri origin,
        Func<HtmlNode, (int Index, string Original)?> findPhoto, int depth)
    {
        if (depth >= 128) return;
        if (node is HtmlTextNode text)
        {
            html.Append(WebUtility.HtmlEncode(HtmlEntity.DeEntitize(text.Text)));
            return;
        }
        if (node.NodeType != HtmlNodeType.Element) return;

        var tag = node.Name;
        var media = ReadMediaNode(node, origin);
        if (media is not null && (tag != "a" || HasClass(node, "ogpCard_link") ||
            HtmlEntity.DeEntitize(node.InnerText).Trim() == ReadAttribute(node, "href")))
        {
            WriteMedia(node, html, origin, media);
            return;
        }
        if (Discarded.Contains(tag)) return;
        if (tag == "img")
        {
            WriteImage(node, html, origin, findPhoto(node));
            return;
        }

        var keep = Elements.Contains(tag);
        if (keep)
        {
            html.Append('<').Append(tag);
            Attribute(html, "style", ReadStyle(node));
            if (tag == "a") WriteLink(node, html, origin);
            if (tag is "td" or "th")
            {
                Attribute(html, "colspan", ReadDimension(node, "colspan"));
                Attribute(html, "rowspan", ReadDimension(node, "rowspan"));
            }
            if (tag == "font")
            {
                foreach (var name in new[] { "color", "size", "face" })
                {
                    var value = ReadAttribute(node, name);
                    if (PlainStyle.IsMatch(value)) Attribute(html, name, value);
                }
            }
            html.Append('>');
            if (tag is "br" or "hr") return;
        }

        foreach (var child in node.ChildNodes) Write(child, html, origin, findPhoto, depth + 1);
        if (keep) html.Append("</").Append(tag).Append('>');
        if (media is not null) WriteMedia(node, html, origin, media);
    }

    internal static bool IsMediaThumbnail(HtmlNode image, Uri origin) =>
        image.Ancestors().Any(node =>
            ((node.Name == "a" && HasClass(node, "ogpCard_link")) ||
             (node.Name == "blockquote" && HasClass(node, "instagram-media"))) &&
            ReadMediaNode(node, origin) is not null);

    private static Media? ReadMediaNode(HtmlNode node, Uri origin)
    {
        if (node.Name == "a")
            return ReadMediaUrl(origin, ReadAttribute(node, "href"));
        if (node.Name == "iframe")
            return ReadMediaUrl(origin, ReadAttribute(node, "data-src"))
                ?? ReadMediaUrl(origin, ReadAttribute(node, "src"));
        if (node.Name != "blockquote" || !HasClass(node, "instagram-media")) return null;

        return ReadMediaUrl(origin, ReadAttribute(node, "data-instgrm-permalink"))
            ?? node.Descendants("a").Select(link => ReadMediaUrl(origin, ReadAttribute(link, "href")))
                .FirstOrDefault(media => media?.Platform == "instagram");
    }

    private static Media? ReadMediaUrl(Uri origin, string value)
    {
        if (!Uri.TryCreate(origin, value, out var url) || url.Scheme is not ("https" or "http") ||
            !url.IsDefaultPort || url.UserInfo.Length != 0) return null;

        var path = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (path.Length == 0) return null;
        if (url.Host is "instagram.com" or "www.instagram.com")
        {
            if (path.Length < 2 || path[0] is not ("p" or "reel" or "tv") || !InstagramId.IsMatch(path[1]))
                return null;
            var permalink = $"https://www.instagram.com/{path[0]}/{path[1]}/";
            return new Media("instagram", path.Length == 2 ? url.AbsoluteUri : permalink, permalink + "embed/", null);
        }

        var shortLink = url.Host == "youtu.be";
        if (!shortLink && url.Host is not ("youtube.com" or "www.youtube.com" or "m.youtube.com" or
            "youtube-nocookie.com" or "www.youtube-nocookie.com")) return null;

        var query = System.Web.HttpUtility.ParseQueryString(url.Query);
        var id = shortLink ? path[0] : path[0] switch
        {
            "watch" => query["v"],
            "embed" or "shorts" or "live" or "v" when path.Length >= 2 => path[1],
            _ => null
        };
        if (id is null || !YouTubeId.IsMatch(id)) return null;

        var start = int.TryParse(query["start"] ?? query["t"], NumberStyles.None, CultureInfo.InvariantCulture,
            out var seconds) && seconds > 0 ? $"&start={seconds.ToString(CultureInfo.InvariantCulture)}" : "";
        var original = !shortLink && path[0] is ("embed" or "v")
            ? $"https://www.youtube.com/watch?v={id}" + (start.Length == 0 ? "" : $"&t={seconds}s")
            : url.AbsoluteUri;
        return new Media("youtube", original, $"https://www.youtube-nocookie.com/embed/{id}?autoplay=1{start}",
            $"https://i.ytimg.com/vi/{id}/hqdefault.jpg");
    }

    private static void WriteMedia(HtmlNode node, StringBuilder html, Uri origin, Media media)
    {
        var title = node.Descendants().FirstOrDefault(child => HasClass(child, "ogpCard_title"))?.InnerText;
        var thumbnail = node.Descendants("img")
            .Where(image => HasClass(image, "ogpCard_image") || HasClass(node, "instagram-media"))
            .SelectMany(image => new[] { ReadAttribute(image, "data-src"), ReadAttribute(image, "src") })
            .Select(source => ReadMediaThumbnail(origin, source))
            .FirstOrDefault(source => source is not null);

        html.Append("<span");
        Attribute(html, "data-ameblo-media", media.Platform);
        Attribute(html, "data-url", media.Url);
        Attribute(html, "data-player", media.Player);
        Attribute(html, "data-thumbnail", thumbnail ?? media.Thumbnail);
        Attribute(html, "data-title", title is null ? null : HtmlEntity.DeEntitize(title).Trim());
        html.Append("></span>");
    }

    private static string? ReadMediaThumbnail(Uri origin, string source)
    {
        if (source.Length == 0 || !Uri.TryCreate(origin, source, out var url) ||
            url.Scheme != "https" || !url.IsDefaultPort || url.UserInfo.Length != 0) return null;

        return url.Host is "stat.ameba.jp" or "c.stat100.ameba.jp" or "i.ytimg.com" or "img.youtube.com" ||
            url.Host.EndsWith(".cdninstagram.com", StringComparison.Ordinal) ||
            url.Host.EndsWith(".fbcdn.net", StringComparison.Ordinal)
            ? url.AbsoluteUri : null;
    }

    private static bool HasClass(HtmlNode node, string name) =>
        ReadAttribute(node, "class").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(name);

    private static void WriteLink(HtmlNode node, StringBuilder html, Uri origin)
    {
        var href = ReadAttribute(node, "href");
        if (href.Length == 0 || href.StartsWith('#') || !Uri.TryCreate(origin, href, out var url)) return;
        if (url.Scheme is "mailto" or "tel")
        {
            Attribute(html, "href", url.AbsoluteUri);
            return;
        }
        if (url.Scheme is not ("http" or "https") || url.UserInfo.Length > 0) return;
        if (node.Descendants("img").Any() && (url.Host == "stat.ameba.jp" ||
            url.Host == "ameblo.jp" && url.AbsolutePath.Contains("/image-", StringComparison.Ordinal))) return;

        Attribute(html, "href", url.AbsoluteUri);
        Attribute(html, "target", "_blank");
        Attribute(html, "rel", "noopener noreferrer");
    }

    private static void WriteImage(HtmlNode node, StringBuilder html, Uri origin, (int Index, string Original)? photo)
    {
        var alt = ReadAttribute(node, "alt");
        var source = photo is { } match ? match.Original + "?cat=256" : ReadImageSource(node, origin);
        if (source is null)
        {
            html.Append(WebUtility.HtmlEncode(alt));
            return;
        }

        html.Append("<img");
        Attribute(html, "src", source);
        Attribute(html, "alt", alt);
        Attribute(html, "width", ReadDimension(node, "width"));
        Attribute(html, "height", ReadDimension(node, "height"));
        Attribute(html, "style", ReadStyle(node));
        Attribute(html, "loading", "lazy");
        Attribute(html, "referrerpolicy", "no-referrer");
        if (photo is { } image) Attribute(html, "data-photo-index", image.Index.ToString(CultureInfo.InvariantCulture));
        html.Append('>');
    }

    private static string? ReadImageSource(HtmlNode node, Uri origin)
    {
        foreach (var attribute in new[] { "data-src", "src" })
        {
            if (Uri.TryCreate(origin, ReadAttribute(node, attribute), out var url) && url.Scheme == "https" &&
                url.IsDefaultPort && url.UserInfo.Length == 0 && url.Host is "stat.ameba.jp" or "c.stat100.ameba.jp" or "emoji.ameba.jp")
                return url.AbsoluteUri;
        }
        return null;
    }

    private static string? ReadStyle(HtmlNode node)
    {
        var styles = new List<string>();
        foreach (var declaration in ReadAttribute(node, "style").Split(';'))
        {
            var separator = declaration.IndexOf(':');
            if (separator < 1) continue;
            var property = declaration[..separator].Trim().ToLowerInvariant();
            if (!StyleProperties.Contains(property)) continue;
            var value = declaration[(separator + 1)..].Trim();
            if (PlainStyle.IsMatch(value) || (property is "color" or "background-color") && FunctionalColor.IsMatch(value))
                styles.Add($"{property}:{value}");
        }
        return styles.Count == 0 ? null : string.Join(';', styles);
    }

    private static string? ReadDimension(HtmlNode node, string name) =>
        int.TryParse(ReadAttribute(node, name), NumberStyles.None, CultureInfo.InvariantCulture, out var size) &&
        size is > 0 and <= 10000 ? size.ToString(CultureInfo.InvariantCulture) : null;

    private static string ReadAttribute(HtmlNode node, string name) =>
        HtmlEntity.DeEntitize(node.GetAttributeValue(name, "")).Trim();

    private static void Attribute(StringBuilder html, string name, string? value)
    {
        if (value is not null) html.Append(' ').Append(name).Append("=\"").Append(WebUtility.HtmlEncode(value)).Append('"');
    }
}
