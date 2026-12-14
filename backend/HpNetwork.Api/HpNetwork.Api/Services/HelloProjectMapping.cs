using System.Security.Cryptography;
using System.Text;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models.HelloProject;

namespace HpNetwork.Api.Services;

internal static class HelloProjectMapping
{
    private const string Origin = "https://helloproject.com";

    public static NewsItemDto ToDto(this HelloProjectNewsItem item)
    {
        var link = item.Link?.Link;
        var url = string.IsNullOrWhiteSpace(link)
            ? $"{Origin}/news/{item.Id}/"
            : ToAbsoluteUrl(link);

        return new NewsItemDto
        {
            Id = item.Id.ToString(),
            Title = item.Title.Content,
            Date = item.Date.ToDateTime(TimeOnly.MinValue),
            Category = item.Tags.ToList(),
            Type = item.Category,
            Flag = item.Flag,
            ArtistIds = item.ArtistsSearch.ToList(),
            Url = url,
            OpensInNewTab = item.Link?.TargetBlank ?? false
        };
    }

    public static ScheduleItemDto ToDto(this HelloProjectScheduleItem item)
    {
        var destination = GetScheduleDestination(item.Link?.Link);
        var identity = string.Join('|',
            item.Date,
            item.Schedule.Start,
            item.Schedule.End,
            item.Title.Content,
            item.Note?.Content,
            item.Link?.Link,
            item.Category,
            item.Status,
            item.IsFc,
            item.IsUpdate,
            string.Join(',', item.ArtistsSearch),
            string.Join(',', item.MembersSearch),
            string.Join(',', item.Tags));

        return new ScheduleItemDto
        {
            Id = CreateStableId(identity),
            EventId = destination.Kind == "event" ? destination.Id : null,
            DestinationKind = destination.Kind,
            DestinationId = destination.Id,
            Date = item.Date,
            StartTime = item.Schedule.Start,
            EndTime = item.Schedule.End,
            TimeLabel = item.Schedule.Label,
            Type = item.Category,
            Title = item.Title.Content,
            Note = item.Note?.Content,
            Artists = item.Tags.ToList(),
            ArtistIds = item.ArtistsSearch.ToList(),
            MemberIds = item.MembersSearch.ToList(),
            IsFanClubOnly = item.IsFc,
            IsUpdate = item.IsUpdate,
            Status = item.Status,
            Url = ToAbsoluteUrl(item.Link?.Link),
            OpensInNewTab = item.Link?.TargetBlank ?? false,
            GoogleCalendarUrl = item.Calendar.Google,
            ICalendarUrl = ResolveICalendarUrl(item.Calendar.Ical)
        };
    }

    public static ReleaseItemDto ToDto(this HelloProjectReleaseItem item) =>
        new()
        {
            Id = item.Id.ToString(),
            Title = item.Title,
            ReleaseDate = item.Date.ToDateTime(TimeOnly.MinValue),
            Category = string.IsNullOrWhiteSpace(item.ReleaseName)
                ? []
                : [item.ReleaseName],
            Types = item.Category.ToList(),
            ReleaseType = item.CategoryLabel,
            Description = item.Description,
            CatalogNumber = item.CatalogNo,
            ArtistIds = item.ArtistsSearch.ToList(),
            ReleaseNameIds = item.ReleaseNamesSearch.ToList(),
            Url = ToAbsoluteUrl(item.Link),
            CoverImageUrl = ToAbsoluteUrl(item.Image.Url)
        };

    public static string ToAbsoluteUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return "";

        if (url.StartsWith("//", StringComparison.Ordinal))
            return $"https:{url}";

        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute))
            return absolute.ToString();

        return $"{Origin}/{url.TrimStart('/')}";
    }

    private static string? ResolveICalendarUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        // A root-relative path can be interpreted as a file URI.
        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && !absolute.IsFile)
            return url;

        return Uri.TryCreate(new Uri(Origin), url, out var resolved) && IsHttpUrl(resolved)
            ? resolved.AbsoluteUri
            : null;
    }

    private static (string Kind, string? Id) GetScheduleDestination(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return ("none", null);

        Uri? absolute = null;
        if (url.StartsWith("//", StringComparison.Ordinal))
            Uri.TryCreate($"https:{url}", UriKind.Absolute, out absolute);
        else
            Uri.TryCreate(url, UriKind.Absolute, out absolute);

        if (absolute is not null &&
            (!IsHttpUrl(absolute) || !IsHelloProjectHost(absolute.Host)))
        {
            return ("external", null);
        }

        var path = absolute?.AbsolutePath ?? url;

        var segments = path
            .Split('?', '#')[0]
            .Trim('/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length >= 2 &&
            segments[0].Equals("event", StringComparison.OrdinalIgnoreCase))
        {
            return ("event", segments[1]);
        }

        if (segments.Length >= 2 &&
            segments[0].Equals("release", StringComparison.OrdinalIgnoreCase))
        {
            return ("release", segments[1]);
        }

        if (segments.Length >= 2 &&
            segments[0].Equals("news", StringComparison.OrdinalIgnoreCase))
        {
            return ("news", segments[1]);
        }

        return ("internal", null);
    }

    private static bool IsHttpUrl(Uri uri) =>
        uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
        uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    private static bool IsHelloProjectHost(string host) =>
        host.Equals("helloproject.com", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("www.helloproject.com", StringComparison.OrdinalIgnoreCase);

    private static string CreateStableId(string value)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(value), hash);
        return Convert.ToHexStringLower(hash[..10]);
    }
}
