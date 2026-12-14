using System.Text.Json;
using HpNetwork.Api.Dtos;
using HtmlAgilityPack;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Services;

public sealed class FilterOptionsService
{
    private const string CacheKey = "hello-project:filter-options";

    private static readonly IReadOnlyList<FilterOptionDto> FallbackGroups =
    [
        Group(3, "モーニング娘。'26", "Morning Musume '26", "morningmusume"),
        Group(29, "アンジュルム", "ANGERME", "angerme"),
        Group(36, "Juice=Juice", "Juice=Juice", "juicejuice"),
        Group(477, "つばきファクトリー", "Tsubaki Factory", "tsubakifactory"),
        Group(585, "BEYOOOOONDS", "BEYOOOOONDS", "beyooooonds"),
        Group(634, "OCHA NORMA", "OCHA NORMA", "ocha-norma"),
        Group(676, "ロージークロニクル", "Rosy Chronicle", "rosy-chronicle"),
        Group(42, "ハロプロ研修生", "Hello! Pro Kenshusei", "kenshusei"),
        Group(509, "ハロプロ研修生北海道", "Hello! Pro Kenshusei Hokkaido", "kenshuseihokkaido")
    ];

    private static readonly IReadOnlyList<ScheduleCategoryOptionDto> ScheduleCategories =
    [
        Category("release", "RELEASE", "RELEASE"),
        Category("event", "EVENT", "CONCERT", "EVENT", "STAGE", "STREAM"),
        Category("media", "MEDIA", "TV", "RADIO", "MAGAZINE", "WEB"),
        Category("anniversary", "ANNIVERSARY", "BIRTHDAY", "ANNIVERSARY"),
        Category("other", "OTHER", "OTHER"),
        Category("ticket", "TICKET", "TICKET")
    ];

    private static readonly IReadOnlyList<ValueLabelOptionDto> ReleaseGenres =
    [
        ValueLabel("", "All types"),
        ValueLabel("single", "Single"),
        ValueLabel("album", "Album"),
        ValueLabel("ep", "EP"),
        ValueLabel("video", "Video"),
        ValueLabel("distribution", "Digital"),
        ValueLabel("photoBook", "Photo book"),
        ValueLabel("book", "Book")
    ];

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<FilterOptionsService> _logger;

    public FilterOptionsService(
        HttpClient http,
        IMemoryCache cache,
        ILogger<FilterOptionsService> logger)
    {
        _http = http;
        _cache = cache;
        _logger = logger;
    }

    public Task<FilterOptionsDto> GetAsync(CancellationToken ct) =>
        _cache.ShareAsync(CacheKey, ct, () => ReadCachedAsync(ct));

    private async Task<FilterOptionsDto> ReadCachedAsync(CancellationToken ct)
    {
        if (_cache.TryGetValue(CacheKey, out FilterOptionsDto? cached) &&
            cached is not null)
        {
            return cached;
        }

        FilterOptionsDto result;

        try
        {
            result = await ReadOfficialOptionsAsync(ct);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or
            JsonException or
            InvalidOperationException)
        {
            _logger.LogWarning(
                exception,
                "The official filter metadata could not be read. Falling back to the group catalog.");

            result = CreateFallback();
        }

        _cache.Set(CacheKey, result, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6),
            SlidingExpiration = TimeSpan.FromHours(1)
        });

        return result;
    }

    private async Task<FilterOptionsDto> ReadOfficialOptionsAsync(
        CancellationToken ct)
    {
        var html = await _http.GetStringAsync("/release/", ct);
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var island = document.DocumentNode.SelectSingleNode(
            "//astro-island[contains(@component-url, 'Release')]");

        var encodedProps = island?.GetAttributeValue("props", "");
        if (string.IsNullOrWhiteSpace(encodedProps))
            throw new InvalidOperationException("The Release component metadata was not found.");

        var props = HtmlEntity.DeEntitize(encodedProps);
        using var json = JsonDocument.Parse(props);
        var root = json.RootElement;

        var profiles = Unwrap(root.GetProperty("allProfiles"));
        var groupIds = ReadIntArray(root.GetProperty("allGroupIds"));
        var groupIdSet = groupIds.ToHashSet();

        var groups = groupIds
            .Select(id => ReadProfileOption(profiles, id))
            .Where(static option => option is not null)
            .Select(static option => option!)
            .ToList();

        var members = profiles
            .EnumerateObject()
            .Select(ReadProfileProperty)
            .Where(static profile =>
                profile is not null &&
                profile.Value.Type.Equals("member", StringComparison.OrdinalIgnoreCase))
            .Select(static profile => profile!.Value.Option)
            .Where(option => !groupIdSet.Contains(option.Id))
            .OrderBy(static option => option.SecondaryName, StringComparer.Ordinal)
            .ThenBy(static option => option.Name, StringComparer.Ordinal)
            .ToList();

        var releaseNames = ReadReleaseNames(root.GetProperty("allReleaseNames"));

        return new FilterOptionsDto
        {
            IsComplete = groups.Count > 0 && members.Count > 0 && releaseNames.Count > 0,
            Groups = groups.Count > 0 ? groups : FallbackGroups,
            Members = members,
            ReleaseNames = releaseNames,
            ScheduleCategories = ScheduleCategories,
            ReleaseGenres = ReleaseGenres
        };
    }

    private static (FilterOptionDto Option, string Type)? ReadProfileProperty(
        JsonProperty property)
    {
        if (!int.TryParse(property.Name, out var id))
            return null;

        return ReadProfile(Unwrap(property.Value), id);
    }

    private static FilterOptionDto? ReadProfileOption(
        JsonElement profiles,
        int id)
    {
        if (!profiles.TryGetProperty(id.ToString(), out var profileEnvelope))
            return null;

        return ReadProfile(Unwrap(profileEnvelope), id)?.Option;
    }

    private static (FilterOptionDto Option, string Type)? ReadProfile(
        JsonElement profile,
        int id)
    {
        var name = ReadString(profile, "nameJa");
        if (string.IsNullOrWhiteSpace(name))
            return null;

        return (
            new FilterOptionDto
            {
                Id = id,
                Name = name,
                SecondaryName = ReadString(profile, "nameKana") ??
                    ReadString(profile, "nameEn"),
                Slug = ReadString(profile, "slug")
            },
            ReadString(profile, "type") ?? "");
    }

    private static IReadOnlyList<FilterOptionDto> ReadReleaseNames(
        JsonElement envelope)
    {
        var items = Unwrap(envelope);
        if (items.ValueKind != JsonValueKind.Array)
            return [];

        return items
            .EnumerateArray()
            .Select(Unwrap)
            .Where(static item => item.ValueKind == JsonValueKind.Object)
            .Select(static item => new FilterOptionDto
            {
                Id = ReadInt(item, "id"),
                Name = ReadString(item, "releaseName") ?? "",
                SecondaryName = ReadString(item, "releaseNameKana")
            })
            .Where(static option => option.Id > 0 && !string.IsNullOrWhiteSpace(option.Name))
            .OrderBy(static option => option.SecondaryName, StringComparer.Ordinal)
            .ThenBy(static option => option.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static IReadOnlyList<int> ReadIntArray(JsonElement envelope)
    {
        var items = Unwrap(envelope);
        if (items.ValueKind != JsonValueKind.Array)
            return [];

        return items
            .EnumerateArray()
            .Select(Unwrap)
            .Where(static item => item.ValueKind == JsonValueKind.Number)
            .Select(static item => item.GetInt32())
            .ToArray();
    }

    private static JsonElement Unwrap(JsonElement element)
    {
        while (
            element.ValueKind == JsonValueKind.Array &&
            element.GetArrayLength() == 2 &&
            element[0].ValueKind == JsonValueKind.Number)
        {
            element = element[1];
        }

        return element;
    }

    private static string? ReadString(JsonElement item, string propertyName)
    {
        if (!item.TryGetProperty(propertyName, out var property))
            return null;

        property = Unwrap(property);
        return property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
    }

    private static int ReadInt(JsonElement item, string propertyName)
    {
        if (!item.TryGetProperty(propertyName, out var property))
            return 0;

        property = Unwrap(property);
        return property.ValueKind == JsonValueKind.Number
            ? property.GetInt32()
            : 0;
    }

    private static FilterOptionsDto CreateFallback() =>
        new()
        {
            IsComplete = false,
            Groups = FallbackGroups,
            ScheduleCategories = ScheduleCategories,
            ReleaseGenres = ReleaseGenres
        };

    private static FilterOptionDto Group(
        int id,
        string name,
        string secondaryName,
        string slug) =>
        new()
        {
            Id = id,
            Name = name,
            SecondaryName = secondaryName,
            Slug = slug
        };

    private static ScheduleCategoryOptionDto Category(
        string key,
        string label,
        params string[] types) =>
        new()
        {
            Key = key,
            Label = label,
            Types = types
        };

    private static ValueLabelOptionDto ValueLabel(string value, string label) =>
        new()
        {
            Value = value,
            Label = label
        };
}
