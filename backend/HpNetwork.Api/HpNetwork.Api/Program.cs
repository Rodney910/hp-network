using System.Threading.RateLimiting;
using HpNetwork.Api.Controllers;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Services
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient();
builder.Services.AddApiTransport();
builder.Services.AddHostedService<ImageSummary>();
builder.Services.AddSingleton<BlogFeedService>();
builder.Services.AddSingleton<FeedIndex>();
builder.Services.AddSingleton<AmebloGalleryService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BlogFeedService>());
builder.Services.AddHttpClient(PhotoDownloadResult.Policy)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddConcurrencyLimiter(PhotoDownloadResult.Policy, limit =>
    {
        limit.PermitLimit = 8;
        limit.QueueLimit = 0;
    });
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var policy = context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>();
        if (policy?.PolicyName != PhotoDownloadResult.Policy)
            return RateLimitPartition.GetNoLimiter("other");

        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});
builder.Services.AddSingleton<InstagramFeedService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<InstagramFeedService>());
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("DevCors", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod());
});

builder.Services.AddHttpClient("ProfileImages", client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("HaroNavi/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<ProfileCache>();
builder.Services.AddSingleton<ProfileImages>();
builder.Services.AddScoped<ProfileCatalog>();
builder.Services.AddHostedService<ProfileSyncService>();
builder.Services.AddSingleton<InstagramRateLimit>();
builder.Services.AddTransient<InstagramRateHandler>();
builder.Services.AddHttpClient("InstagramPublic", client =>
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
builder.Services.AddSingleton<InstagramPublicFeed>();
builder.Services.AddSingleton<InstagramVideos>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<InstagramPublicFeed>());
builder.Services.AddSingleton<InstagramPhotos>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<InstagramPhotos>());

builder.Services.AddScoped<NewsService>();
builder.Services.AddScoped<ScheduleService>();
builder.Services.AddScoped<EventsService>();
builder.Services.AddScoped<ReleaseService>();
builder.Services.AddScoped<HomeService>();

var app = builder.Build();

// Swagger
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
if (!app.Environment.IsDevelopment())
    app.UseStaticFiles();

app.UseRouting();
app.UseApiTransport();
if (app.Environment.IsDevelopment())
    app.UseCors("DevCors");

app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
if (!app.Environment.IsDevelopment())
{
    app.MapFallback("/api/{**path}", () => Results.NotFound());
    app.MapFallbackToFile("index.html");
}
app.Run();
