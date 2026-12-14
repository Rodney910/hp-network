using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HpNetwork.Api.Scraping.Scrapers;

internal sealed record InstagramItem(string Id, string Shortcode, DateTimeOffset Published,
    string Caption, InstagramAsset[] Media);
internal sealed record InstagramAsset(string Id, string Url, bool Video);

internal static class InstagramScraper
{
    public static async Task<(List<InstagramItem> Items, int Skipped)> ReadAsync(
        HttpClient client, string username, CancellationToken ct)
    {
        var html = await client.GetStringAsync($"https://www.instagram.com/{username}/embed/", ct);
        using var data = ReadMedia(html);
        var result = new List<InstagramItem>();
        var skipped = 0;
        foreach (var wrapper in data.RootElement.EnumerateArray())
        {
            try
            {
                result.Add(ReadItem(wrapper.GetProperty("shortcode_media")));
            }
            catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or
                InvalidDataException or FormatException or ArgumentOutOfRangeException)
            {
                skipped++;
            }
        }
        return (result, skipped);
    }

    private static InstagramItem ReadItem(JsonElement post)
    {
        var id = post.GetProperty("id").GetString();
        var code = post.GetProperty("shortcode").GetString();
        if (string.IsNullOrEmpty(id) || code is null || !Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{1,64}\z"))
            throw new InvalidDataException("Invalid Instagram post identifier.");
        var caption = "";
        if (post.TryGetProperty("edge_media_to_caption", out var captions) &&
            captions.TryGetProperty("edges", out var edges) && edges.GetArrayLength() > 0)
            caption = edges[0].GetProperty("node").GetProperty("text").GetString()?.Trim() ?? "";

        var assets = new List<InstagramAsset>();
        if (post.TryGetProperty("edge_sidecar_to_children", out var children) &&
            children.ValueKind == JsonValueKind.Object)
            foreach (var child in children.GetProperty("edges").EnumerateArray())
                assets.Add(Asset(child.GetProperty("node")));
        if (assets.Count == 0) assets.Add(Asset(post));
        return new(id, code,
            DateTimeOffset.FromUnixTimeSeconds(post.GetProperty("taken_at_timestamp").GetInt64()),
            caption, assets.ToArray());
    }

    private static InstagramAsset Asset(JsonElement node) => new(
        node.GetProperty("id").GetString()!, node.GetProperty("display_url").GetString()!,
        node.TryGetProperty("is_video", out var video) && video.ValueKind == JsonValueKind.True);

    internal sealed record Photo(string Id, Uri? Largest);

    internal sealed record Detail(Photo?[] Photos, Uri?[] Videos);

    internal static async Task<Detail> ReadDetailAsync(HttpClient client, string code, CancellationToken ct)
    {
        if (!Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{1,64}\z")) throw new InvalidDataException();
        var html = await client.GetStringAsync($"https://www.instagram.com/p/{code}/embed/", ct);
        using var data = ReadMedia(html, "shortcode_media");
        var post = data.RootElement;
        if (post.GetProperty("shortcode").GetString() != code || Blocked(post)) return new([], []);
        JsonElement[] nodes = post.TryGetProperty("edge_sidecar_to_children", out var children) &&
            children.ValueKind == JsonValueKind.Object
            ? children.GetProperty("edges").EnumerateArray().Select(edge => edge.GetProperty("node")).ToArray()
            : [post];
        return new(nodes.Select(ReadPhoto).ToArray(), nodes.Select(ReadVideo).ToArray());
    }

    private static Photo? ReadPhoto(JsonElement node)
    {
        if (Blocked(node) || (node.TryGetProperty("is_video", out var video) && video.ValueKind == JsonValueKind.True))
            return null;
        var choices = new List<(Uri Url, long Pixels)>();
        void Add(JsonElement item, string property, JsonElement size, string width, string height)
        {
            if (!item.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(value.GetString(), UriKind.Absolute, out var url) || !IsMediaUrl(url)) return;
            var pixels = size.ValueKind == JsonValueKind.Object &&
                size.TryGetProperty(width, out var w) && size.TryGetProperty(height, out var h) &&
                w.TryGetInt32(out var x) && h.TryGetInt32(out var y) ? (long)x * y : 0;
            choices.Add((url, pixels));
        }
        node.TryGetProperty("dimensions", out var dimensions);
        Add(node, "display_url", dimensions, "width", "height");
        if (node.TryGetProperty("display_resources", out var resources) && resources.ValueKind == JsonValueKind.Array)
            foreach (var resource in resources.EnumerateArray())
                Add(resource, "src", resource, "config_width", "config_height");
        return new(node.GetProperty("id").GetString()!, choices.OrderByDescending(c => c.Pixels)
            .Select(c => c.Url).FirstOrDefault());
    }

    private static Uri? ReadVideo(JsonElement node)
    {
        if (Blocked(node) || !node.TryGetProperty("video_url", out var value) ||
            value.ValueKind != JsonValueKind.String ||
            !Uri.TryCreate(value.GetString(), UriKind.Absolute, out var url) || !IsMediaUrl(url)) return null;
        return url;
    }

    private static bool Blocked(JsonElement node) =>
        node.TryGetProperty("copyright_blocked", out var blocked) && blocked.ValueKind == JsonValueKind.True;

    internal static bool IsMediaUrl(Uri url) => url.Scheme == "https" && url.IsDefaultPort && url.UserInfo.Length == 0 &&
        (url.Host.EndsWith(".cdninstagram.com", StringComparison.OrdinalIgnoreCase) ||
         url.Host.EndsWith(".fbcdn.net", StringComparison.OrdinalIgnoreCase));

    // Decode the JSON string inside the script without evaluating JavaScript.
    private static JsonDocument ReadMedia(string html, string field = "graphql_media")
    {
        var key = $"\"{field}\"";
        var start = html.IndexOf($"\\\"{field}\\\"", StringComparison.Ordinal);
        if (start < 0) start = html.IndexOf($"\\u0022{field}\\u0022", StringComparison.Ordinal);
        if (start >= 0)
        {
            for (var i = start - 1; i >= 0; i--)
            {
                if (html[i] != '"') continue;
                var j = i - 1;
                while (j >= 0 && html[j] == '\\') j--;
                if ((i - j) % 2 == 0) continue;
                html = DecodeString(html.AsSpan(i));
                break;
            }
        }
        start = html.IndexOf(key, StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException("Missing public Instagram media.");
        var payload = html.AsSpan(start + key.Length).TrimStart();
        if (payload.IsEmpty || payload[0] != ':')
            throw new InvalidDataException("Unexpected public Instagram media format.");
        var buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetByteCount(payload[1..]));
        try
        {
            var length = Encoding.UTF8.GetBytes(payload[1..], buffer);
            var reader = new Utf8JsonReader(buffer.AsSpan(0, length));
            return JsonDocument.ParseValue(ref reader);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static string DecodeString(ReadOnlySpan<char> input)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetByteCount(input));
        try
        {
            var length = Encoding.UTF8.GetBytes(input, buffer);
            var reader = new Utf8JsonReader(buffer.AsSpan(0, length));
            if (reader.Read() && reader.TokenType == JsonTokenType.String) return reader.GetString()!;
            throw new InvalidDataException("Invalid Instagram payload.");
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }
}
