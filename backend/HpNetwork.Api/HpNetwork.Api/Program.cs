using HpNetwork.Api.Scraping.Clients;
using HpNetwork.Api.Scraping.Scrapers;
using HpNetwork.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Services
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient();
builder.Services.AddHttpClient("Ameblo", client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("HaroNavi/1.0");
});
builder.Services.AddSingleton<BlogFeedService>();
builder.Services.AddSingleton<AmebloGalleryService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BlogFeedService>());
builder.Services.AddHttpClient("GalleryPhotos", client =>
{
    client.Timeout = TimeSpan.FromSeconds(20);
    client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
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

builder.Services.AddHttpClient<HelloProjectClient>(http =>
{
    http.BaseAddress = new Uri("https://helloproject.com");
    http.Timeout = TimeSpan.FromSeconds(30);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("HpNetwork/2.0");
});

builder.Services.AddHttpClient<NewsScraper>(http =>
{
    http.BaseAddress = new Uri("https://helloproject.com");
    http.Timeout = TimeSpan.FromSeconds(30);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("HpNetwork/2.0");
});

builder.Services.AddHttpClient<EventsScraper>(http =>
{
    http.BaseAddress = new Uri("https://helloproject.com");
    http.Timeout = TimeSpan.FromSeconds(30);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("HpNetwork/2.0");
});

builder.Services.AddHttpClient<ReleaseScraper>(http =>
{
    http.BaseAddress = new Uri("https://helloproject.com");
    http.Timeout = TimeSpan.FromSeconds(30);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("HpNetwork/2.0");
});

builder.Services.AddHttpClient<FilterOptionsService>(http =>
{
    http.BaseAddress = new Uri("https://helloproject.com");
    http.Timeout = TimeSpan.FromSeconds(30);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("HpNetwork/2.0");
});

builder.Services.AddHttpClient<GroupProfileScraper>(http =>
{
    http.BaseAddress = new Uri("https://helloproject.com");
    http.Timeout = TimeSpan.FromSeconds(15);
    http.DefaultRequestHeaders.UserAgent.ParseAdd("HpNetwork/2.0");
});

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
app.UseCors("DevCors");
app.UseAuthorization();
app.MapControllers();
app.Run();
