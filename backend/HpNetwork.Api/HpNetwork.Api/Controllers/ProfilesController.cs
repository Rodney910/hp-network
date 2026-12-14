using System.Text.RegularExpressions;
using HpNetwork.Api.Dtos;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using HpNetwork.Api.Services;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/profiles")]
public sealed class ProfilesController(
    ProfileCatalog catalog,
    ProfileImages images,
    ILogger<ProfilesController> logger) : ControllerBase
{
    [HttpGet("images/{fileName}")]
    public IActionResult Image(string fileName)
    {
        if (images.Find(fileName) is not { } image) return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
        return PhysicalFile(image.Path, image.Type);
    }

    [HttpGet("photo")]
    [EnableRateLimiting(PhotoDownloadResult.Policy)]
    public IActionResult DownloadPhoto(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var photo) || photo.Scheme != Uri.UriSchemeHttps ||
            photo.Host != "helloproject.com" || !photo.IsDefaultPort || photo.UserInfo.Length != 0 ||
            photo.Query.Length != 0 || photo.Fragment.Length != 0 ||
            !Regex.IsMatch(photo.AbsolutePath, @"^/upload/images/[a-z0-9_-]+\.(webp|jpe?g|png|avif)$", RegexOptions.IgnoreCase))
            return BadRequest("Invalid official photo URL.");

        if (images.Version(photo.AbsoluteUri) is { } version && images.Find(version) is { } cached &&
            cached.Type != "image/svg+xml")
            return PhysicalFile(cached.Path, cached.Type, Path.GetFileName(photo.AbsolutePath));
        return new PhotoDownloadResult(photo);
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
            var roster = await catalog.MembersAsync(group.ArtistId, group.Slug, ct);
            return Ok(roster with { ImageVersions = images.Versions(roster.Members.Select(item => item.PhotoUrl)) });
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
            var members = await catalog.MembersAsync(group.ArtistId, group.Slug, ct);
            var member = members.Members.FirstOrDefault(member =>
                member.Slug.Equals(memberSlug, StringComparison.OrdinalIgnoreCase));
            if (member is null)
                return NotFound();

            var profile = await catalog.MemberAsync(group.ArtistId, group.Slug, member, ct);
            return Ok(profile with
            {
                ImageVersions = images.Versions(profile.Photos.Select(item => item.Url).Append(profile.PortraitUrl))
            });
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

    private async Task<GroupProfileDto?> ReadProfileAsync(int artistId, string slug, CancellationToken ct)
    {
        try
        {
            var profile = await catalog.GroupAsync(artistId, slug, ct);
            return profile with { ImageVersions = images.Versions(profile.PhotoUrls.Append(profile.LogoUrl)) };
        }
        catch (Exception exception) when (!ct.IsCancellationRequested &&
            exception is HttpRequestException or OperationCanceledException or InvalidDataException)
        {
            logger.LogWarning(exception, "Could not read the official group profile {Slug}", slug);
            return null;
        }
    }
}
