using System.IO.Compression;
using System.Net;
using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using Microsoft.AspNetCore.ResponseCompression;

namespace HpNetwork.Api.Services;

internal static class ApiTransport
{
    internal static void AddApiTransport(this IServiceCollection services)
    {
        // Typed clients get independent HttpClient instances over one handler pool.
        var official = services.AddHttpClient("HelloProject", client =>
        {
            client.BaseAddress = new Uri("https://helloproject.com");
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("HpNetwork/2.0");
        }).ConfigurePrimaryHttpMessageHandler(TextHandler).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        official.AddTypedClient<HelloProjectClient>();
        official.AddTypedClient<NewsScraper>();
        official.AddTypedClient<EventsScraper>();
        official.AddTypedClient<ReleaseScraper>();
        official.AddTypedClient<FilterOptionsService>();
        official.AddTypedClient<GroupProfileScraper>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            return new GroupProfileScraper(client);
        });

        services.AddHttpClient("Ameblo", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("HaroNavi/1.0");
        }).ConfigurePrimaryHttpMessageHandler(TextHandler).SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
            options.MimeTypes = ["application/json", "application/problem+json", "text/plain", "text/html", "application/xml", "text/xml"];
        });
        services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
    }

    private static SocketsHttpHandler TextHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.All,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };

    internal static void UseApiTransport(this WebApplication app)
    {
        var compress = app.Configuration.GetValue("Transport:ResponseCompression", true);
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), api =>
        {
            api.UseMiddleware<ApiTiming>();
            if (compress) api.UseResponseCompression();
        });
    }
}
