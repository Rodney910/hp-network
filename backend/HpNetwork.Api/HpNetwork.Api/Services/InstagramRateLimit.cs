using System.Net;

namespace HpNetwork.Api.Services;

// Share Instagram's retry window across discovery, previews, originals and video.
public sealed class InstagramRateLimit
{
    private readonly Lock gate = new();
    private DateTimeOffset until;

    public bool Paused
    {
        get { lock (gate) return DateTimeOffset.UtcNow < until; }
    }

    public void Pause(DateTimeOffset deadline)
    {
        bool started;
        lock (gate)
        {
            if (deadline <= until) return;
            started = until <= DateTimeOffset.UtcNow;
            until = deadline;
        }
        if (started) BackendMetrics.InstagramPause();
    }
}

public sealed class InstagramRateHandler(InstagramRateLimit limit) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (limit.Paused)
            throw new HttpRequestException("Instagram is rate limited.", null, HttpStatusCode.TooManyRequests);
        var response = await base.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retry = response.Headers.RetryAfter;
            var now = DateTimeOffset.UtcNow;
            var deadline = retry?.Date ?? now + (retry?.Delta ?? TimeSpan.FromMinutes(15));
            limit.Pause(deadline > now ? deadline : now.AddMinutes(15));
        }
        return response;
    }
}
