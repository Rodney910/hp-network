using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;
using Xunit;

namespace HpNetwork.Api.Tests;

public class MetricsTests
{
    [Fact]
    public void InstagramMetricsSeparateTransferredBytesFromCacheHits()
    {
        var events = new ConcurrentBag<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, current) =>
        {
            if (instrument.Meter.Name == "HaroNavi.Backend" && instrument.Name.StartsWith("haronavi.instagram."))
                current.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            if (tags.Length == 0 || tags[0].Value as string != "fixture") return;
            events.Add(tags.Length == 1 ? $"bytes:{value}" : $"{tags[1].Value}:{value}");
        });
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
        {
            if (instrument.Name == "haronavi.instagram.duration" && tags[0].Value as string == "fixture" && value >= 0)
                events.Add("duration");
        });
        listener.Start();
        BackendMetrics.InstagramQuery("fixture", "partial", Stopwatch.GetTimestamp());
        BackendMetrics.InstagramFile("fixture", "download", 2048);
        BackendMetrics.InstagramFile("fixture", "hit");
        Assert.Equal(["bytes:2048", "download:1", "duration", "hit:1"], events.Order().ToArray());
    }

    [Fact]
    public void MeasuresSyncDurationAndDistinguishesDownloadsFromReuse()
    {
        var events = new ConcurrentBag<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, current) =>
        {
            if (instrument.Meter.Name == "HaroNavi.Backend") current.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            if (instrument.Name == "haronavi.images" && tags[0].Value as string == "test" && value == 1)
                events.Add((string)tags[1].Value!);
        });
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
        {
            if (instrument.Name == "haronavi.sync.duration" && tags[0].Value as string == "test" && value >= 0)
                events.Add("sync");
        });
        listener.Start();
        BackendMetrics.Sync("test", Stopwatch.GetTimestamp());
        BackendMetrics.Image("test", 500);
        BackendMetrics.Image("test");
        Assert.Equal(["download", "reuse", "sync"], events.Order().ToArray());
    }

    [Fact]
    public async Task RecordsStatusAndTemplateWithoutQueryOrIdentifiers()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/post/123456789";
        context.Request.QueryString = new QueryString("?filter=private");
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask,
            RoutePatternFactory.Parse("/api/post/{id}"), 0, null, "post"));
        var logger = new Capture();
        var middleware = new ApiTiming(ctx =>
        {
            ctx.Response.ContentType = "application/json";
            ctx.Response.StatusCode = 503;
            return Task.CompletedTask;
        }, logger);
        await middleware.InvokeAsync(context);
        Assert.Equal(LogLevel.Warning, logger.Level);
        Assert.Contains("/api/post/{id}", logger.Message);
        Assert.Contains("503", logger.Message);
        Assert.DoesNotContain("123456789", logger.Message);
        Assert.DoesNotContain("private", logger.Message);
    }

    private sealed class Capture : ILogger<ApiTiming>
    {
        public LogLevel Level { get; private set; }
        public string Message { get; private set; } = "";
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format)
        {
            Level = level;
            Message = format(state, ex);
        }
    }
}
