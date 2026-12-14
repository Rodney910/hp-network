using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace HpNetwork.Api.Services;

internal static class BackendMetrics
{
    private static readonly Meter Meter = new("HaroNavi.Backend");
    private static readonly Histogram<double> SyncDuration = Meter.CreateHistogram<double>("haronavi.sync.duration", "ms");
    private static readonly Counter<long> Images = Meter.CreateCounter<long>("haronavi.images", "{image}");
    private static readonly Histogram<double> InstagramDuration = Meter.CreateHistogram<double>("haronavi.instagram.duration", "ms");
    private static readonly Counter<long> InstagramMedia = Meter.CreateCounter<long>("haronavi.instagram.media", "{request}");
    private static readonly Counter<long> InstagramBytes = Meter.CreateCounter<long>("haronavi.instagram.bytes", "By");
    private static readonly Counter<long> InstagramPauses = Meter.CreateCounter<long>("haronavi.instagram.pauses", "{pause}");

    internal static double InstagramQuery(string operation, string result, long started)
    {
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        InstagramDuration.Record(elapsed, new("operation", operation), new("result", result));
        return elapsed;
    }

    internal static void InstagramFile(string kind, string result, int length = 0)
    {
        InstagramMedia.Add(1, new("kind", kind), new("result", result));
        if (length > 0) InstagramBytes.Add(length, new KeyValuePair<string, object?>("kind", kind));
        if (kind != "video" && result is "download" or "hit") Image("instagram", length);
    }

    internal static void InstagramPause() => InstagramPauses.Add(1);
    private static long downloaded, reused, bytes;

    internal static double Sync(string source, long started)
    {
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        SyncDuration.Record(elapsed, new KeyValuePair<string, object?>("source", source));
        return elapsed;
    }

    internal static void Image(string source, int downloadedBytes = 0)
    {
        if (downloadedBytes > 0)
        {
            Interlocked.Increment(ref downloaded);
            Interlocked.Add(ref bytes, downloadedBytes);
        }
        else Interlocked.Increment(ref reused);
        Images.Add(1, new("source", source), new("result", downloadedBytes > 0 ? "download" : "reuse"));
    }

    internal static (long Downloaded, long Reused, long Bytes) Totals =>
        (Interlocked.Read(ref downloaded), Interlocked.Read(ref reused), Interlocked.Read(ref bytes));
}

internal sealed class ImageSummary(ILogger<ImageSummary> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var previous = BackendMetrics.Totals;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(ct))
        {
            var current = BackendMetrics.Totals;
            if (current == previous) continue;
            logger.LogInformation("Images in the last minute: {Downloaded} downloaded ({Bytes} bytes), {Reused} reused",
                current.Downloaded - previous.Downloaded, current.Bytes - previous.Bytes, current.Reused - previous.Reused);
            previous = current;
        }
    }
}

// ASP.NET Core already records http.server.request.duration. Log endpoint
// templates only, never raw paths, signed URLs or query strings.
internal sealed class ApiTiming(RequestDelegate next, ILogger<ApiTiming> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
        var started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        catch
        {
            logger.Log(context.RequestAborted.IsCancellationRequested ? LogLevel.Debug : LogLevel.Warning,
                "API {Route} interrupted after {ElapsedMs:F1} ms", route, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }

        var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var status = context.Response.StatusCode;
        var level = status >= 500 || ms >= 1000 ? LogLevel.Warning :
            context.Response.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) is true
                ? LogLevel.Information : LogLevel.Debug;
        if (!logger.IsEnabled(level)) return;
        logger.Log(level, "API {Route} {Status} in {ElapsedMs:F1} ms ({Encoding})",
            route, status, ms, context.Response.Headers.ContentEncoding.ToString() is { Length: > 0 } encoding ? encoding : "identity");
    }
}
