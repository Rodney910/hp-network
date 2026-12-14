namespace HpNetwork.Api.Services;

internal static class InstagramServices
{
    internal static void AddInstagram(this IServiceCollection services)
    {
        services.AddSingleton<InstagramFeedService>();
        services.AddSingleton<InstagramRateLimit>();
        services.AddSingleton<IInstaloader, Instaloader>();
        services.AddSingleton<InstagramExtractor>();
        services.AddTransient<InstagramRateHandler>();
        services.AddHttpClient("InstagramPublic", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(25);
            client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("HaroNavi/1.0");
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        }).AddHttpMessageHandler<InstagramRateHandler>();
        services.AddSingleton<InstagramPublicFeed>();
        services.AddSingleton<InstagramRecentFeed>();
        services.AddSingleton<InstagramVideos>();
        services.AddSingleton<InstagramMediaCache>();
        services.AddSingleton<InstagramPhotos>();
    }
}
