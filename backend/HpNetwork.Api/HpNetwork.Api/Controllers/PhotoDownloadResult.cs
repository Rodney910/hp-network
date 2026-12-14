using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace HpNetwork.Api.Controllers;

internal sealed class PhotoDownloadResult(Uri photo) : IActionResult
{
    public const string Policy = "GalleryPhotos";
    private const int MaxBytes = 20 * 1024 * 1024;

    public async Task ExecuteResultAsync(ActionContext context)
    {
        var http = context.HttpContext;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var ct = timeout.Token;
        using var client = http.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient(Policy);
        try
        {
            using var upstream = await client.GetAsync(photo, HttpCompletionOption.ResponseHeadersRead, ct);
            var headers = upstream.Content.Headers;
            var contentType = GetContentType(headers.ContentType?.MediaType);
            if (upstream.StatusCode != HttpStatusCode.OK || contentType is null ||
                headers.ContentLength is 0 or > MaxBytes)
                throw new InvalidDataException("Unexpected photo response.");

            await using var stream = await upstream.Content.ReadAsStreamAsync(ct);
            var disposition = new ContentDispositionHeaderValue("attachment");
            disposition.SetHttpFileName(Path.GetFileName(photo.AbsolutePath));
            http.Response.GetTypedHeaders().ContentDisposition = disposition;
            http.Response.ContentType = contentType;
            http.Response.ContentLength = headers.ContentLength;
            await CopyPhotoAsync(stream, http.Response.Body, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException)
        {
            if (http.RequestAborted.IsCancellationRequested) return;
            var logger = http.RequestServices.GetRequiredService<ILogger<PhotoDownloadResult>>();
            logger.LogWarning(ex, "Could not download photo from {Host}", photo.Host);
            if (http.Response.HasStarted)
            {
                // A truncated file must not look like a completed download.
                http.Abort();
                return;
            }

            http.Response.Clear();
            await Results.Problem(statusCode: StatusCodes.Status502BadGateway,
                title: "The photo is unavailable.").ExecuteAsync(http);
        }
    }

    private string? GetContentType(string? mediaType) => (photo.Host, mediaType?.ToLowerInvariant()) switch
    {
        ("stat.ameba.jp", "image/jpeg" or "image/jpg") => "image/jpeg",
        ("helloproject.com", "image/jpeg" or "image/webp" or "image/png" or "image/avif") => mediaType,
        _ => null
    };

    private static async Task CopyPhotoAsync(Stream source, Stream destination, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        var total = 0;
        int count;
        while ((count = await source.ReadAsync(buffer.AsMemory(), ct)) > 0)
        {
            total += count;
            if (total > MaxBytes)
                throw new InvalidDataException("Photo exceeded the download limit.");
            await destination.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        if (total == 0) throw new InvalidDataException("Empty photo response.");
    }
}
