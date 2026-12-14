using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace HpNetwork.Api.Scraping.Scrapers;

internal sealed record InstagramItem(string Id, string Shortcode, DateTimeOffset Published,
    string Caption, InstagramAsset[] Media, string? Owner = null,
    string[]? Coauthors = null, bool EstimatedDate = false);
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
            caption, assets.ToArray(), Owner(post), Collaborators(post));
    }

    private static string? Owner(JsonElement post) =>
        post.TryGetProperty("owner", out var owner) && owner.ValueKind == JsonValueKind.Object &&
        owner.TryGetProperty("username", out var name) ? name.GetString() : null;

    private static string[]? Collaborators(JsonElement post)
    {
        if (!post.TryGetProperty("coauthor_producers", out var users) && !post.TryGetProperty("coauthors", out users))
            return null;
        if (users.ValueKind != JsonValueKind.Array) return null;
        return users.EnumerateArray().Select(u => u.ValueKind == JsonValueKind.String
            ? u.GetString() : u.GetProperty("username").GetString()).OfType<string>()
            .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static InstagramAsset Asset(JsonElement node) => new(
        node.GetProperty("id").GetString()!, node.GetProperty("display_url").GetString()!,
        node.TryGetProperty("is_video", out var video) && video.ValueKind == JsonValueKind.True);

    internal sealed record Photo(string Id, Uri? Largest);

    internal sealed record Detail(Photo?[] Photos, Uri?[] Videos, InstagramAsset[]? Assets = null,
        DateTimeOffset? Published = null, bool Restricted = false, string? Owner = null,
        string[]? Coauthors = null, string? Caption = null, string? Id = null)
    {
        internal bool Complete => Assets is { Length: > 0 } && Assets.Select((asset, i) =>
            asset.Video ? Videos[i] is not null : Photos[i]?.Largest is not null).All(ok => ok);
    }

    internal static async Task<Detail> ReadDetailAsync(HttpClient client, string code, CancellationToken ct,
        string? singlePhotoId = null)
    {
        if (!Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{1,64}\z")) throw new InvalidDataException();
        var html = await client.GetStringAsync($"https://www.instagram.com/p/{code}/embed/", ct);
        if (singlePhotoId is not null && !html.Contains("shortcode_media", StringComparison.Ordinal))
            return ReadEmbeddedImage(html, code, singlePhotoId);
        using var data = ReadMedia(html, "shortcode_media");
        return ParseDetail(data.RootElement, code);
    }

    internal static Detail ParseDetail(JsonElement post, string code)
    {
        if (post.GetProperty("shortcode").GetString() != code || Blocked(post))
            return new([], [], Restricted: true);
        JsonElement[] nodes = post.TryGetProperty("edge_sidecar_to_children", out var children) &&
            children.ValueKind == JsonValueKind.Object
            ? children.GetProperty("edges").EnumerateArray().Select(edge => edge.GetProperty("node")).ToArray()
            : [post];
        var restricted = nodes.Any(Blocked);
        var assets = !restricted && nodes.All(n => n.TryGetProperty("id", out var id) &&
            !string.IsNullOrEmpty(id.GetString()) && n.TryGetProperty("display_url", out var preview) &&
            Uri.TryCreate(preview.GetString(), UriKind.Absolute, out var url) && IsMediaUrl(url))
            ? nodes.Select(Asset).ToArray() : null;
        DateTimeOffset? published = post.TryGetProperty("taken_at_timestamp", out var timestamp) &&
            timestamp.ValueKind == JsonValueKind.Number && timestamp.TryGetInt64(out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
        var caption = post.TryGetProperty("caption", out var text) && text.ValueKind == JsonValueKind.String
            ? text.GetString() : null;
        if (caption is null && post.TryGetProperty("edge_media_to_caption", out var captions) &&
            captions.ValueKind == JsonValueKind.Object && captions.TryGetProperty("edges", out var edges) &&
            edges.ValueKind == JsonValueKind.Array && edges.GetArrayLength() > 0)
            caption = edges[0].GetProperty("node").GetProperty("text").GetString();
        return new(nodes.Select(ReadPhoto).ToArray(), nodes.Select(ReadVideo).ToArray(), assets, published, restricted,
            Owner(post), Collaborators(post), caption,
            post.TryGetProperty("id", out var postId) ? postId.GetString() : null);
    }

    // Plain image embeds have no shortcode_media. Never use a carousel cover as a full post.
    private static Detail ReadEmbeddedImage(string html, string code, string id)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var image = doc.DocumentNode.SelectSingleNode("//a[@class='EmbeddedMedia']/img[@class='EmbeddedMediaImage']");
        if (image is null || !Uri.TryCreate(image.ParentNode.GetAttributeValue("href", ""), UriKind.Absolute, out var link)
            || link.Host is not ("www.instagram.com" or "instagram.com") || link.AbsolutePath.TrimEnd('/') != "/p/" + code)
            throw new InvalidDataException("Missing embedded Instagram image.");

        var choices = new List<(Uri Url, int Width)>();
        void Add(string value, int width)
        {
            if (Uri.TryCreate(System.Net.WebUtility.HtmlDecode(value), UriKind.Absolute, out var url) && IsMediaUrl(url))
                choices.Add((url, width));
        }
        Add(image.GetAttributeValue("src", ""), 0);
        foreach (var candidate in image.GetAttributeValue("srcset", "").Split(','))
        {
            var parts = candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].EndsWith('w') && int.TryParse(parts[1].AsSpan(0, parts[1].Length - 1),
                out var width) && width > 0) Add(parts[0], width);
        }
        if (choices.Count == 0) throw new InvalidDataException("No valid Instagram image URL.");
        var preview = choices.MinBy(c => Math.Abs(c.Width - 640)).Url;
        return new([new Photo(id, choices.MaxBy(c => c.Width).Url)], [null],
            [new InstagramAsset(id, preview.AbsoluteUri, false)]);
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
