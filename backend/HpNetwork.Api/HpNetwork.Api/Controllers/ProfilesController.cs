using System.Text.RegularExpressions;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/profiles")]
public sealed class ProfilesController(
    GroupProfileScraper scraper,
    IMemoryCache cache,
    IHttpClientFactory clients,
    ILogger<ProfilesController> logger) : ControllerBase
{
    [HttpGet("photo")]
    public async Task<IActionResult> DownloadPhoto(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var photo) || photo.Scheme != Uri.UriSchemeHttps ||
            photo.Host != "helloproject.com" || !photo.IsDefaultPort || photo.UserInfo.Length != 0 ||
            photo.Query.Length != 0 || photo.Fragment.Length != 0 ||
            !Regex.IsMatch(photo.AbsolutePath, @"^/upload/images/[a-z0-9_-]+\.(webp|jpe?g|png|avif)$", RegexOptions.IgnoreCase))
            return BadRequest("Invalid official photo URL.");

        try
        {
            using var client = clients.CreateClient("GalleryPhotos");
            using var response = await client.GetAsync(photo, ct);
            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (response.IsSuccessStatusCode && contentType is "image/webp" or "image/jpeg" or "image/png" or "image/avif")
                return File(await response.Content.ReadAsByteArrayAsync(ct), contentType, Path.GetFileName(photo.AbsolutePath));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not download the official gallery photo {Photo}", photo.AbsolutePath);
        }

        return Problem(statusCode: StatusCodes.Status502BadGateway, title: "The official photo is unavailable.");
    }

    [HttpGet("groups")]
    public async Task<ActionResult<GroupProfilesDto>> Get(CancellationToken ct)
    {
        var results = await Task.WhenAll(GroupProfileScraper.Groups.Select(async group =>
            (group.Slug, Profile: await ReadProfileAsync(group.ArtistId, group.Slug, ct))));

        var profiles = results.Select(result => result.Profile).OfType<GroupProfileDto>().ToArray();
        if (profiles.Length == 0)
            return Problem(statusCode: StatusCodes.Status502BadGateway,
                title: "Hello! Project group profiles are unavailable.");

        var unavailable = results.Where(result => result.Profile is null)
            .Select(result => result.Slug).ToArray();
        return Ok(new GroupProfilesDto(profiles, unavailable));
    }

    [HttpGet("groups/{slug}/members")]
    public async Task<ActionResult<GroupMembersDto>> GetMembers(string slug, CancellationToken ct)
    {
        var group = GroupProfileScraper.Groups.FirstOrDefault(group =>
            group.Slug.Equals(slug, StringComparison.OrdinalIgnoreCase));
        if (group.Slug is null)
            return NotFound();

        try
        {
            return Ok(await ReadMembersAsync(group.ArtistId, group.Slug, ct));
        }
        catch (Exception exception) when (!ct.IsCancellationRequested &&
            exception is HttpRequestException or OperationCanceledException or InvalidDataException)
        {
            logger.LogWarning(exception, "Could not read the official member list for {Slug}", group.Slug);
            return Problem(statusCode: StatusCodes.Status502BadGateway,
                title: "The official group member list is unavailable.");
        }
    }

    [HttpGet("groups/{slug}/members/{memberSlug}")]
    public async Task<ActionResult<MemberProfileDto>> GetMember(string slug, string memberSlug, CancellationToken ct)
    {
        var group = GroupProfileScraper.Groups.FirstOrDefault(group =>
            group.Slug.Equals(slug, StringComparison.OrdinalIgnoreCase));
        if (group.Slug is null)
            return NotFound();

        try
        {
            var members = await ReadMembersAsync(group.ArtistId, group.Slug, ct);
            var member = members?.Members.FirstOrDefault(member =>
                member.Slug.Equals(memberSlug, StringComparison.OrdinalIgnoreCase));
            if (member is null)
                return NotFound();

            var profile = await cache.GetOrCreateAsync(
                $"hello-project:member-profile:{group.Slug}:{member.Slug}", async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6);
                    return await scraper.ReadMemberAsync(group.ArtistId, group.Slug, member, ct);
                });
            return Ok(profile);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested &&
            exception is HttpRequestException or OperationCanceledException or InvalidDataException)
        {
            logger.LogWarning(exception, "Could not read the official profile for {GroupSlug}/{MemberSlug}",
                group.Slug, memberSlug);
            return Problem(statusCode: StatusCodes.Status502BadGateway,
                title: "The official member profile is unavailable.");
        }
    }

    private Task<GroupMembersDto?> ReadMembersAsync(int artistId, string slug, CancellationToken ct) =>
        cache.GetOrCreateAsync($"hello-project:group-members:{slug}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6);
            return await scraper.ReadMembersAsync(artistId, slug, ct);
        });

    private async Task<GroupProfileDto?> ReadProfileAsync(int artistId, string slug, CancellationToken ct)
    {
        try
        {
            return await cache.GetOrCreateAsync($"hello-project:group-profile:{slug}", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6);
                return await scraper.ReadAsync(artistId, slug, ct);
            });
        }
        catch (Exception exception) when (!ct.IsCancellationRequested &&
            exception is HttpRequestException or OperationCanceledException or InvalidDataException)
        {
            logger.LogWarning(exception, "Could not read the official group profile {Slug}", slug);
            return null;
        }
    }
}
