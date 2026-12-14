using System.Text.Json;
using HpNetwork.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace HpNetwork.Api.Tests;

internal sealed class StubLoader(string? listing = null, string? detail = null) : IInstaloader
{
    public int Details { get; private set; }

    public Task<JsonElement?> QueryAsync(string operation, string target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (operation == "detail") Details++;
        var json = operation == "list" ? listing : detail;
        return Task.FromResult<JsonElement?>(json is null ? null : JsonSerializer.Deserialize<JsonElement>(json));
    }

    internal InstagramExtractor Extractor(IMemoryCache cache) =>
        new(this, cache, new InstagramRateLimit(), NullLogger<InstagramExtractor>.Instance);
}
