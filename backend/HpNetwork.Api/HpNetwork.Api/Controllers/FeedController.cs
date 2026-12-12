using System.Globalization;
using System.Text.Json;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/feed")]
public sealed class FeedController(BlogFeedService feed, InstagramFeedService instagram, IHttpClientFactory clients,
    AmebloGalleryService gallery, ILogger<FeedController> logger) : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromQuery] string? after, [FromQuery] string? source,
        [FromQuery] int? groupId, [FromQuery] string? author)
    {
        var all = feed.Posts.Concat(instagram.Posts).ToArray();
        var groupPosts = all.Where(post => groupId is null || post.GroupId == groupId).ToArray();
        var filtered = groupPosts.Where(post =>
            (source is null || post.Source == source) &&
            (author is null || post.Author == author))
            .OrderByDescending(post => post.Published)
            .ThenBy(post => post.Url, StringComparer.Ordinal).ToArray();
        var start = 0;
        if (after is not null)
        {
            var position = Array.FindIndex(filtered, post => post.Url == after);
            if (position < 0) return BadRequest("Unknown feed cursor.");
            start = position + 1;
        }
        var items = filtered.Skip(start).Take(12).ToArray();
        return Ok(new {
            items,
            syncing = feed.Syncing || !feed.Ready,
            next = start + items.Length < filtered.Length ? items[^1].Url : null,
            sources = groupPosts.Select(post => post.Source).Distinct().Order(),
            groups = all.Select(post => post.GroupId).Distinct().Order(),
            authors = groupPosts.Select(post => post.Author).OfType<string>().Distinct().Order()
        });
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
    public async Task<IActionResult> DownloadGalleryPhoto(string blog, string entryId, int index, CancellationToken ct)
    {
        try
        {
            var url = await gallery.ReadPhotoAsync(blog, entryId, index, ct);
            return url is null ? NotFound() : await DownloadPhotoAsync(url, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException or InvalidDataException or JsonException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Ameblo photo is unavailable.");
        }
    }

    [HttpGet("photo")]
    public async Task<IActionResult> DownloadPhoto([FromQuery] string postUrl, [FromQuery] int index, CancellationToken ct)
    {
        var photos = feed.Posts.FirstOrDefault(post => post.Url == postUrl)?.PhotoUrls;
        if (photos is null || index < 0 || index >= photos.Length ||
            BlogFeedService.ReadOriginalPhotoUrl(photos[index]) is not { } url)
            return NotFound();

        return await DownloadPhotoAsync(url, ct);
    }

    private async Task<IActionResult> DownloadPhotoAsync(string url, CancellationToken ct)
    {
        try
        {
            using var client = clients.CreateClient("GalleryPhotos");
            using var response = await client.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode ||
                response.Content.Headers.ContentType?.MediaType is not ("image/jpeg" or "image/jpg"))
                return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Ameblo photo is unavailable.");

            var jpeg = await response.Content.ReadAsByteArrayAsync(ct);
            return File(jpeg, "image/jpeg", Path.GetFileName(new Uri(url).AbsolutePath));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Ameblo photo is unavailable.");
        }
    }
}
