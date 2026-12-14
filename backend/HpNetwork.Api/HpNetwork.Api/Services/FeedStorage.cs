using System.Text.Json;
using System.Threading.Channels;

namespace HpNetwork.Api.Services;

internal static class FeedStorage
{
    internal static async Task<T[]> ReadAsync<T>(string path, CancellationToken ct)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await JsonSerializer.DeserializeAsync<T[]>(input, cancellationToken: ct)
            ?? throw new InvalidDataException("Empty feed archive.");
    }

    internal static async Task SaveAsync<T>(string path, T[] posts, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, FileOptions.Asynchronous))
                await JsonSerializer.SerializeAsync(output, posts, cancellationToken: ct);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}

// Snapshots are complete replacements. Only the latest one needs to reach disk.
internal sealed class FeedWriter<T> : IAsyncDisposable
{
    private readonly Channel<T[]> queue = Channel.CreateBounded<T[]>(new BoundedChannelOptions(1)
    {
        SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest
    });
    private readonly CancellationTokenSource stopping = new();
    private readonly Task worker;

    internal FeedWriter(string path, ILogger logger) => worker = WriteAsync(path, logger);
    internal void Schedule(T[] snapshot) => queue.Writer.TryWrite(snapshot);

    private async Task WriteAsync(string path, ILogger logger)
    {
        T[]? latest = null;
        while (latest is not null || await queue.Reader.WaitToReadAsync())
        {
            var retry = latest is not null;
            try { await Task.Delay(TimeSpan.FromSeconds(retry ? 30 : 2), stopping.Token); }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
            if (queue.Reader.TryRead(out var next)) latest = next;
            if (latest is null) continue;
            try
            {
                await FeedStorage.SaveAsync(path, latest, CancellationToken.None);
                latest = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Cannot persist feed {Path}", path);
                if (stopping.IsCancellationRequested && !queue.Reader.TryPeek(out _)) break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        queue.Writer.TryComplete();
        stopping.Cancel();
        await worker;
        stopping.Dispose();
    }
}
