using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace HpNetwork.Api.Services;

// Local files use a 64-character hash and an allowlisted extension. Only index
// completed files; writers register them after the atomic move.
internal sealed class ImageFileIndex
{
    internal sealed record Entry(string Name, string Path, string Type);
    private readonly ConcurrentDictionary<string, Entry> files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> types;
    private readonly string folder;
    internal string DirectoryPath { get; }
    private readonly bool scanned;
    private static readonly Regex ValidName = new(@"\A[A-F0-9]{64}\.[a-z]+\z");

    internal ImageFileIndex(string directory, Dictionary<string, string> mimeTypes)
    {
        DirectoryPath = directory;
        folder = Path.Combine(directory, "images");
        types = mimeTypes;
        try
        {
            if (Directory.Exists(folder))
                foreach (var path in Directory.EnumerateFiles(folder))
                    Register(Path.GetFileName(path));
            scanned = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A partial scan must not prevent the API starting. Probe on demand.
            scanned = false;
        }
    }

    internal void Register(string name)
    {
        if (!ValidName.IsMatch(name) || !types.TryGetValue(Path.GetExtension(name), out var type)) return;
        var entry = new Entry(name, Path.Combine(folder, name), type);
        files[name] = entry;
        var key = name[..64];
        files.AddOrUpdate(key, entry, (_, previous) =>
        {
            if (previous.Name == name) return entry;
            // Match the previous extension search order if several formats coexist.
            foreach (var extension in types.Keys)
            {
                if (name.EndsWith(extension, StringComparison.Ordinal)) return entry;
                if (previous.Name.EndsWith(extension, StringComparison.Ordinal)) return previous;
            }
            return entry;
        });
    }

    internal Entry? Lookup(string name, bool verify = true)
    {
        if (files.TryGetValue(name, out var entry))
        {
            if (!verify || File.Exists(entry.Path)) return entry;
            files.TryRemove(new(entry.Name, entry));
            if (files.TryRemove(new(entry.Name[..64], entry)) && name.Length != 64)
                RestoreAlias(entry.Name[..64]);
        }
        else if (scanned) return null;

        if (name.Length == 64) return RestoreAlias(name);
        return Probe(name);
    }

    private Entry? RestoreAlias(string key)
    {
        foreach (var extension in types.Keys)
            if (Probe(key + extension) is { } found) return found;
        return null;
    }

    private Entry? Probe(string name)
    {
        if (!ValidName.IsMatch(name) || !types.ContainsKey(Path.GetExtension(name)) ||
            !File.Exists(Path.Combine(folder, name))) return null;
        Register(name);
        return files.GetValueOrDefault(name);
    }

    internal (string Path, string Type)? Find(string name) =>
        Lookup(name) is { } entry ? (entry.Path, entry.Type) : null;
}
