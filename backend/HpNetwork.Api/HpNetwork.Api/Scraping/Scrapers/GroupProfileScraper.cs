using System.Globalization;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using HpNetwork.Api.Dtos;
using HtmlAgilityPack;

namespace HpNetwork.Api.Scraping.Scrapers;

public sealed class GroupProfileScraper(HttpClient http)
{
    // One scraper per ProfileCatalog scope. The synchronization scope lasts one pass.
    private readonly ConcurrentDictionary<string, Lazy<Task<(Uri Url, HtmlNode Root)>>> pages = new();
    internal static IReadOnlyList<(int ArtistId, string Slug)> Groups { get; } =
    [
        (3, "morningmusume"),
        (29, "angerme"),
        (36, "juicejuice"),
        (477, "tsubakifactory"),
        (585, "beyooooonds"),
        (634, "ochanorma"),
        (676, "rosychronicle")
    ];

    public async Task<GroupProfileDto> ReadAsync(int artistId, string slug, CancellationToken ct)
    {
        var (pageUrl, root) = await ReadGroupPageAsync(slug, ct);
        var modal = root.SelectSingleNode("//*[@data-modal='groupHeader']");
        var name = ReadText(modal?.SelectSingleNode(".//h2"));
        var description = ReadText(modal?.SelectSingleNode(
            ".//*[contains(@class, 'modalProp--groupProfile__content')]/p"));
        var logo = ReadUrl(pageUrl, root.SelectSingleNode(
            "//h1[contains(@class, 'GroupHeader__logo')]/img"), "src");
        var photos = (root.SelectNodes("//*[@data-id='groupImages']" +
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' swiper-slide ')]//img")
            ?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>())
            .Select(node => ReadUrl(pageUrl, node, "src"))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .ToArray();

        if (name.Length == 0 || description.Length == 0 || logo is null || photos.Length == 0)
            throw new InvalidDataException($"Incomplete group profile for {slug}.");

        var socials = new List<GroupSocialLinkDto>();
        var links = root.SelectNodes("//*[contains(@class, 'GroupHeader__socials')]//a[@href]");
        foreach (var link in links?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>())
        {
            var url = ReadUrl(pageUrl, link, "href");
            var platform = link.SelectSingleNode(".//img")?.GetAttributeValue("alt", "")?.Trim();
            if (url is not null && !string.IsNullOrWhiteSpace(platform))
                socials.Add(new GroupSocialLinkDto(platform.ToLowerInvariant(), url));
        }

        return new GroupProfileDto(artistId, slug, name, description, logo, photos,
            socials.Distinct().ToArray(), pageUrl.AbsoluteUri);
    }

    public async Task<GroupMembersDto> ReadMembersAsync(int artistId, string slug, CancellationToken ct)
    {
        var (pageUrl, root) = await ReadGroupPageAsync(slug, ct);
        var links = root.SelectNodes("//*[@id='Member']//a[contains(@class, 'MemberPanel__link')]");
        var members = new List<MemberPreviewDto>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var link in links?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>())
        {
            var profileUrl = ReadUrl(pageUrl, link, "href");
            if (profileUrl is null)
                continue;

            var uri = new Uri(profileUrl);
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (uri.Host != pageUrl.Host || segments.Length != 2 || segments[0] != slug)
                continue;

            var nameJa = ReadText(link.SelectSingleNode(".//*[contains(@class, 'MemberPanel__nameJa')]"));
            var nameEn = ReadText(link.SelectSingleNode(".//*[contains(@class, 'MemberPanel__nameEn')]"));
            if (nameJa.Length == 0 || !seen.Add(segments[1]))
                continue;

            var role = ReadText(link.SelectSingleNode(".//*[contains(@class, 'MemberPanel__role')]"));
            var photo = ReadUrl(pageUrl, link.SelectSingleNode(
                ".//*[contains(@class, 'MemberPanel__image')]//img"), "src");
            members.Add(new MemberPreviewDto(segments[1], nameJa, nameEn,
                role.Length > 0 ? role : null, photo, uri.GetLeftPart(UriPartial.Path)));
        }

        if (members.Count == 0)
            throw new InvalidDataException($"Member list missing or empty for {slug}.");

        return new GroupMembersDto(artistId, slug, members);
    }

    public async Task<MemberProfileDto> ReadMemberAsync(int artistId, string groupSlug,
        MemberPreviewDto member, CancellationToken ct)
    {
        var pageUrl = new Uri(member.SourceUrl);
        var document = new HtmlDocument { OptionEnableBreakLineForInnerText = true };
        document.LoadHtml(await http.GetStringAsync(pageUrl, ct));

        var header = document.DocumentNode.SelectSingleNode("//div[contains(@class, 'MemberHeader__content')]");
        var heading = header?.SelectSingleNode(".//h1");
        var nameJa = ReadText(heading);
        if (header is null || nameJa.Length == 0)
            throw new InvalidDataException($"Member profile is missing for {groupSlug}/{member.Slug}.");

        var names = ReadText(heading?.SelectSingleNode("following-sibling::div[1]"))
            .Split(['／', '/'], 2, StringSplitOptions.TrimEntries);

        var details = new List<MemberProfileFieldDto>();
        DateOnly? birthDate = null;
        DateOnly[] joinDates = [];
        MemberColorDto? color = null;
        foreach (var field in header.SelectNodes(".//dl[contains(@class, 'MemberHeader__detail')]")
            ?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>())
        {
            var label = ReadText(field.SelectSingleNode("./dt"));
            var valueNode = field.SelectSingleNode("./dd");
            var value = ReadText(valueNode);
            if (label.Length == 0 || value.Length == 0)
                continue;

            details.Add(new MemberProfileFieldDto(label, value));
            switch (label)
            {
                case "生年月日":
                    birthDate = ReadDates(value).FirstOrDefault();
                    break;
                case "ハロー！プロジェクト加入":
                    joinDates = ReadDates(value).OfType<DateOnly>().ToArray();
                    break;
                case "メンバーカラー":
                    var style = valueNode?.GetAttributeValue("style", "") ?? "";
                    var hex = Regex.Match(style, @"\bbackground-color\s*:\s*(#[0-9a-f]{6})(?![0-9a-f])",
                        RegexOptions.IgnoreCase).Groups[1].Value;
                    color = new MemberColorDto(value, hex.Length > 0 ? hex.ToUpperInvariant() : null);
                    break;
            }
        }

        var photos = new List<MemberProfilePhotoDto>();
        var seenPhotos = new HashSet<string>(StringComparer.Ordinal);
        var images = document.DocumentNode.SelectNodes("//*[@data-id='memberImages']" +
            "//*[contains(concat(' ', normalize-space(@class), ' '), ' swiper-slide ')]//img");
        foreach (var image in images?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>())
        {
            var url = ReadUrl(pageUrl, image, "src");
            if (url is not null && seenPhotos.Add(url))
                photos.Add(new MemberProfilePhotoDto(url, ReadDimension(image, "width"), ReadDimension(image, "height")));
        }

        var socials = new List<GroupSocialLinkDto>();
        var links = header.SelectNodes(".//a[contains(concat(' ', normalize-space(@class), ' '), ' SocialIcon ')]");
        foreach (var link in links?.AsEnumerable() ?? Enumerable.Empty<HtmlNode>())
        {
            var platform = link.SelectSingleNode(".//img")?.GetAttributeValue("alt", "").Trim();
            var url = ReadUrl(pageUrl, link, "href");
            if (url is null && Uri.TryCreate(link.GetAttributeValue("href", "").Trim(), UriKind.Absolute, out var legacy)
                && legacy.Scheme == Uri.UriSchemeHttp && legacy.Host == "ameblo.jp" && legacy.IsDefaultPort)
                url = new UriBuilder(legacy) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.AbsoluteUri;

            if (url is not null && !string.IsNullOrEmpty(platform))
                socials.Add(new GroupSocialLinkDto(platform.ToLowerInvariant(), url));
        }

        return new MemberProfileDto(artistId, groupSlug, member.Slug, nameJa,
            names[0].Length > 0 ? names[0] : member.NameEn,
            names.Length > 1 && names[1].Length > 0 ? names[1] : null, member.Role, member.PhotoUrl,
            member.SourceUrl, birthDate, joinDates, color, details, photos, socials.Distinct().ToArray());
    }

    private static IEnumerable<DateOnly?> ReadDates(string value) =>
        Regex.Matches(value, @"[0-9]{4}年[0-9]{1,2}月[0-9]{1,2}日")
            .Select(match => DateOnly.TryParseExact(match.Value, "yyyy年M月d日", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? (DateOnly?)date : null);

    private static int? ReadDimension(HtmlNode image, string attribute) =>
        int.TryParse(image.GetAttributeValue(attribute, ""), out var size) && size > 0 ? size : null;

    private async Task<(Uri Url, HtmlNode Root)> ReadGroupPageAsync(string slug, CancellationToken ct)
    {
        var page = pages.GetOrAdd(slug, key => new(() => DownloadPageAsync(key, ct)));
        return await page.Value.WaitAsync(ct);
    }

    private async Task<(Uri Url, HtmlNode Root)> DownloadPageAsync(string slug, CancellationToken ct)
    {
        var pageUrl = new Uri(http.BaseAddress!, $"/{slug}/");
        var document = new HtmlDocument();
        document.LoadHtml(await http.GetStringAsync(pageUrl, ct));
        return (pageUrl, document.DocumentNode);
    }

    private static string ReadText(HtmlNode? node) =>
        HtmlEntity.DeEntitize(node?.InnerText ?? "").Trim();

    private static string? ReadUrl(Uri pageUrl, HtmlNode? node, string attribute)
    {
        var value = HtmlEntity.DeEntitize(node?.GetAttributeValue(attribute, "") ?? "").Trim();
        return value.Length > 0 && Uri.TryCreate(pageUrl, value, out var url) &&
            url.Scheme == Uri.UriSchemeHttps ? url.AbsoluteUri : null;
    }
}
