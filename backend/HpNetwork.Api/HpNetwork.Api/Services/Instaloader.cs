using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace HpNetwork.Api.Services;

public interface IInstaloader
{
    Task<JsonElement?> QueryAsync(string operation, string target, CancellationToken ct);
}

// One process per server keeps Instaloader's request history between accounts.
public sealed class Instaloader(IConfiguration config, IHostEnvironment environment,
    InstagramRateLimit limit, ILogger<Instaloader> logger) : IInstaloader, IDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private readonly bool enabled = config.GetValue("Instagram:Instaloader:Enabled", true);
    private readonly int count = Math.Clamp(config.GetValue("Instagram:Instaloader:RecentPosts", 12), 1, 50);
    private readonly int timeout = Math.Clamp(config.GetValue("Instagram:Instaloader:TimeoutSeconds", 60), 1, 180);
    private Process? worker;
    private DateTimeOffset retryAt;

    public async Task<JsonElement?> QueryAsync(string operation, string target, CancellationToken ct)
    {
        if (!enabled || limit.Paused) return null;
        await gate.WaitAsync(ct);
        try
        {
            if (limit.Paused || DateTimeOffset.UtcNow < retryAt) return null;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(timeout));
            worker ??= Start();
            var message = JsonSerializer.Serialize(new { operation, target, count });
            await worker.StandardInput.WriteLineAsync(message.AsMemory(), deadline.Token);
            var line = await worker.StandardOutput.ReadLineAsync(deadline.Token);
            if (line is null) throw new EndOfStreamException();
            var reply = JsonSerializer.Deserialize<JsonElement>(line);
            if (reply.TryGetProperty("data", out var data)) return data;
            if (reply.TryGetProperty("wait", out var wait))
            {
                retryAt = DateTimeOffset.UtcNow.AddSeconds(wait.GetInt32());
                logger.LogInformation("Instaloader cooling down until {RetryAt}", retryAt);
                return null;
            }
            var error = reply.GetProperty("error").GetString();
            if (error == "RateLimited") limit.Pause(DateTimeOffset.UtcNow.AddMinutes(15));
            logger.LogWarning("Instaloader {Operation} failed for {Target}: {Error}", operation, target, error);
            return null;
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or
            InvalidOperationException or JsonException or OperationCanceledException or KeyNotFoundException)
        {
            // A late reply must never be consumed as the answer to the next request.
            Stop();
            ct.ThrowIfCancellationRequested();
            retryAt = DateTimeOffset.UtcNow.AddMinutes(5);
            logger.LogWarning(ex, "Instaloader unavailable. Using the native extractor until {RetryAt}", retryAt);
            return null;
        }
        finally { gate.Release(); }
    }

    private Process Start()
    {
        var local = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", ".venv",
            OperatingSystem.IsWindows() ? "Scripts/python.exe" : "bin/python"));
        var python = config["Instagram:Instaloader:Python"];
        if (string.IsNullOrWhiteSpace(python))
            python = environment.IsDevelopment() && File.Exists(local) ? local :
                OperatingSystem.IsWindows() ? "python" : "python3";
        var start = new ProcessStartInfo(python)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "-I", "-B", "-u", Path.Combine(AppContext.BaseDirectory, "Scraping", "instaloader_worker.py") }
        };
        var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start Instaloader.");
        process.BeginErrorReadLine();
        return process;
    }

    private void Stop()
    {
        if (worker is null) return;
        try { if (!worker.HasExited) worker.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { /* Exited during shutdown. */ }
        finally { worker.Dispose(); worker = null; }
    }

    public void Dispose()
    {
        Stop();
        gate.Dispose();
    }
}
