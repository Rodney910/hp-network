using System.Globalization;
using System.Text.Json;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Scrapers;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/feed")]
public sealed class FeedController(BlogFeedService feed, FeedIndex index,
    InstagramPublicFeed publicFeed, InstagramPhotos instagramPhotos,
    AmebloGalleryService gallery, ILogger<FeedController> logger) : ControllerBase
{
    private string InstagramImageUrl(string file) =>
        $"{Request.Scheme}://{Request.Host}{Request.PathBase}/api/feed/instagram/images/{file}";

    private string? InstagramVideoUrl(string? key) => key is null ? null :
        $"{Request.Scheme}://{Request.Host}{Request.PathBase}/api/feed/instagram/videos/{key}";

    [HttpGet]
    public IActionResult Get([FromQuery] string? after, [FromQuery] string? source,
        [FromQuery] int? groupId, [FromQuery] string? author)
    {
        var page = index.Current.Read(after, source, groupId, author);
        if (page is null) return BadRequest("Unknown feed cursor.");
        var items = page.Items.Select(post =>
        {
            if (post.Source != "Instagram" || post.PhotoUrls is not { Length: > 0 }) return post;
            var photos = post.PhotoUrls.Select(InstagramImageUrl).ToArray();
            return post with { Image = photos[0], PhotoUrls = photos,
                VideoUrls = post.VideoUrls?.Select(InstagramVideoUrl).ToArray() };
        }).ToArray();
        var includesAmeblo = source is null or "Ameblo";
        var unavailable = (includesAmeblo && feed.IsUnavailable(groupId)) ||
            (source == "Instagram" && publicFeed.IsUnavailable(groupId));
        return Ok(new {
            items,
            unavailable,
            syncing = (includesAmeblo && (feed.Syncing || (!feed.Ready && !unavailable))) ||
                (source == "Instagram" && publicFeed.Syncing && items.Length == 0),
            next = page.Next, sources = page.Sources, groups = page.Groups, authors = page.Authors
        });
    }

    [HttpGet("posts/instagram/{shortcode}")]
    public IActionResult GetInstagramPost(string shortcode)
    {
        var post = publicFeed.Current.ByCode.GetValueOrDefault(shortcode);
        if (post is null) return NotFound();
        return Ok(new
        {
            post.Id, post.Shortcode, post.GroupId, post.Author, post.Username, post.Published, post.Caption,
            url = $"https://www.instagram.com/p/{post.Shortcode}/",
            photos = post.Media.Select((m, index) => new { index, previewUrl = InstagramImageUrl(m.FileName),
                originalUrl = m.Video ? InstagramImageUrl(m.FileName) :
                    $"{Request.Scheme}://{Request.Host}{Request.PathBase}/api/feed/instagram/photos/{post.Shortcode}/{index}/{m.FileName}",
                m.Video,
                videoUrl = m.Video ? InstagramVideoUrl($"{post.Shortcode}/{index}") : null })
        });
    }

    [HttpGet("instagram/photos/{shortcode}/{index:int}/{preview}")]
    public async Task<IActionResult> InstagramPhoto(string shortcode, int index, string preview, CancellationToken ct)
    {
        var post = publicFeed.Current.ByCode.GetValueOrDefault(shortcode);
        if (post is null || index < 0 || index >= post.Media.Length || post.Media[index].FileName != preview)
            return NotFound();
        var file = await instagramPhotos.ResolveAsync(post, index, ct);
        if (file == preview && post.Media[index].PendingUrl is not null)
            await publicFeed.EnsurePreviewAsync(post.Media[index], ct);
        if (publicFeed.Find(file) is not { } image) return NotFound();
        Response.Headers.CacheControl = file == preview ? "no-store" : "public, max-age=31536000, immutable";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(image.Path, image.Type);
    }

    [HttpGet("instagram/videos/{shortcode}/{index:int}")]
    [EnableRateLimiting(PhotoDownloadResult.Policy)]
    public async Task<IActionResult> InstagramVideo(string shortcode, int index,
        [FromServices] InstagramVideos videos, CancellationToken ct)
    {
        var path = await videos.GetAsync(shortcode, index, ct);
        if (path is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=86400";
        return PhysicalFile(path, "video/mp4", enableRangeProcessing: true);
    }

    [HttpGet("instagram/images/{file}")]
    public async Task<IActionResult> InstagramImage(string file, CancellationToken ct)
    {
        if (publicFeed.Current.Pending.TryGetValue(file, out var media))
            await publicFeed.EnsurePreviewAsync(media, ct);
        if (publicFeed.Find(file) is not { } image) return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(image.Path, image.Type);
    }

    [HttpGet("posts/ameblo/{blog}/{entryId}")]
    public async Task<ActionResult<AmebloPostDetailDto>> GetAmebloPost(string blog, string entryId, CancellationToken ct)
    {
        try
        {
            var post = await feed.ReadPostDetailAsync(blog, entryId, ct);
            return post is null ? NotFound() : Ok(post);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException or InvalidDataException or JsonException)
        {
            logger.LogWarning(ex, "Could not read Ameblo post {Blog}/{EntryId}", blog, entryId);
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "The Ameblo post is unavailable.");
        }
    }

    [HttpGet("gallery/instagram/available")]
    public IActionResult InstagramGalleryAvailable(int groupId, string author) =>
        Ok(publicFeed.HasGallery(groupId, author));

    [HttpGet("gallery/instagram")]
    public IActionResult GetInstagramGallery(int groupId, string month, string? author, DateOnly? after)
    {
        if (!GroupProfileScraper.Groups.Any(g => g.ArtistId == groupId)) return BadRequest("Unknown gallery group.");
        if (string.IsNullOrEmpty(month) || month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date.Year < 2 || date > AmebloGalleryService.CurrentMonth)
            return BadRequest("Invalid gallery month.");
        if (after is { } day && (day.Year != date.Year || day.Month != date.Month))
            return BadRequest("Invalid gallery cursor.");
        return Ok(InstagramGallery.Read(publicFeed.Posts, groupId, author, date, after, InstagramImageUrl));
    }

    [HttpGet("gallery")]
    public async Task<ActionResult<GalleryPage>> GetGallery(int groupId, string? month, string? author,
        Guid? after, CancellationToken ct)
    {
        if (!AmebloGalleryService.HasGroup(groupId)) return BadRequest("Unknown gallery group.");
        var date = AmebloGalleryService.CurrentMonth;
        if (month is not null && (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date))) return BadRequest("Use YYYY-MM for the month.");

        try
        {
            var page = await gallery.ReadAsync(groupId, date, AmebloGalleryService.MatchName(author), after, ct);
            return page is null ? BadRequest("Invalid or expired gallery cursor.") : Ok(page);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException or InvalidDataException or JsonException)
        {
            logger.LogWarning(ex, "Could not read Ameblo gallery for group {GroupId} in {Month}", groupId, date);
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Ameblo gallery is unavailable.");
        }
    }

    [HttpGet("gallery/photo")]
    [EnableRateLimiting(PhotoDownloadResult.Policy)]
    public async Task<IActionResult> DownloadGalleryPhoto(string blog, string entryId, int index, CancellationToken ct)
    {
        try
        {
            var url = await gallery.ReadPhotoAsync(blog, entryId, index, ct);
            return url is null ? NotFound() : new PhotoDownloadResult(new Uri(url));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException or InvalidDataException or JsonException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Ameblo photo is unavailable.");
        }
    }

    [HttpGet("photo")]
    [EnableRateLimiting(PhotoDownloadResult.Policy)]
    public async Task<IActionResult> DownloadPhoto([FromQuery] string postUrl, [FromQuery] int index, CancellationToken ct)
    {
        if (postUrl.StartsWith("https://www.instagram.com/p/", StringComparison.Ordinal))
        {
            const string prefix = "https://www.instagram.com/p/";
            if (!postUrl.EndsWith('/') || postUrl.Length <= prefix.Length) return NotFound();
            var post = publicFeed.Current.ByCode.GetValueOrDefault(postUrl[prefix.Length..^1]);
            if (post is null || index < 0 || index >= post.Media.Length) return NotFound();
            var file = await instagramPhotos.ResolveAsync(post, index, ct);
            if (file == post.Media[index].FileName && post.Media[index].PendingUrl is not null)
                await publicFeed.EnsurePreviewAsync(post.Media[index], ct);
            if (publicFeed.Find(file) is not { } image) return NotFound();
            Response.Headers.CacheControl = "no-store";
            return PhysicalFile(image.Path, image.Type, $"{post.Shortcode}-{index + 1}{Path.GetExtension(image.Path)}");
        }
        var photos = feed.Find(postUrl)?.PhotoUrls;
        if (photos is null || index < 0 || index >= photos.Length ||
            BlogFeedService.ReadOriginalPhotoUrl(photos[index]) is not { } url)
            return NotFound();

        return new PhotoDownloadResult(new Uri(url));
    }
}
