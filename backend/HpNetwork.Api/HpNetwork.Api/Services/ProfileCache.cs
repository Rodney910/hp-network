using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HpNetwork.Api.Services;

// Each profile has its own timestamp and lock. Readers can use a previous snapshot during refresh.
public sealed class ProfileCache(IConfiguration config, ILogger<ProfileCache> logger)
{
    private sealed record Snapshot<T>(DateTimeOffset Updated, T Value);
    private readonly ConcurrentDictionary<string, object> snapshots = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();
    internal volatile bool Discovering;

    public string DirectoryPath { get; } = Path.GetFullPath(config["Profiles:Directory"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaroNavi", "profiles"));

    private string SnapshotPath(string key) =>
        Path.Combine(DirectoryPath, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".json");

    private Snapshot<T>? Read<T>(string key) where T : class
    {
        if (snapshots.TryGetValue(key, out var current)) return (Snapshot<T>)current;
        var path = SnapshotPath(key);
        if (!File.Exists(path)) return null;
        try
        {
            var saved = JsonSerializer.Deserialize<Snapshot<T>>(File.ReadAllBytes(path));
            if (saved?.Value is not null) return (Snapshot<T>)snapshots.GetOrAdd(key, saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(ex, "Could not read profile cache file {File}", path);
        }
        return null;
    }

    public T? Peek<T>(string key) where T : class => Read<T>(key)?.Value;

    public async Task<T> GetAsync<T>(string key, TimeSpan interval, bool refresh,
        Func<T?, Task<T>> fetch, CancellationToken ct) where T : class
    {
        bool IsCurrent(Snapshot<T> item) => !refresh || DateTimeOffset.UtcNow - item.Updated < interval;

        var saved = Read<T>(key);
        if (saved is not null && IsCurrent(saved)) return saved.Value;

        var gate = locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            saved = Read<T>(key);
            if (saved is not null && IsCurrent(saved)) return saved.Value;
            T value;
            try
            {
                value = await fetch(saved?.Value);
            }
            catch (Exception ex) when (saved is not null && !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Keeping previous snapshot for {Key}", key);
                return saved.Value;
            }

            var snapshot = new Snapshot<T>(DateTimeOffset.UtcNow, value);
            snapshots[key] = snapshot;
            var path = SnapshotPath(key);
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await using (var output = File.Create(temp))
                        await JsonSerializer.SerializeAsync(output, snapshot, cancellationToken: ct);
                    File.Move(temp, path, overwrite: true);
                }
                finally
                {
                    File.Delete(temp);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not persist profile cache file {File}", path);
            }
            return value;
        }
        finally
        {
            gate.Release();
        }
    }
}
