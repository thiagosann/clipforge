using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Pipeline;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Ingestion;

/// <summary>
/// FileSystemWatcher fires "Created" as soon as the copy STARTS (a 10 GB PS5 capture takes a while to land),
/// can fire several times per file and can overflow its buffer. So events only enqueue candidates; a file is
/// yielded once its size is stable and it can be opened exclusively. Files already present at startup are picked up too.
/// </summary>
public sealed class FolderIngestionSource(IOptions<PipelineOptions> options, ILogger<FolderIngestionSource> logger) : IIngestionSource
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".mov", ".webm" };
    private static readonly TimeSpan StabilityWindow = TimeSpan.FromSeconds(5);

    public async IAsyncEnumerable<string> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var folder = options.Value.InputFolder;
        Directory.CreateDirectory(folder);

        var candidates = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        var seen = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        void Enqueue(string path)
        {
            if (Extensions.Contains(Path.GetExtension(path)) && seen.TryAdd(path, 0))
                candidates.Writer.TryWrite(path);
        }

        using var watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            InternalBufferSize = 64 * 1024
        };
        watcher.Created += (_, e) => Enqueue(e.FullPath);
        watcher.Renamed += (_, e) => Enqueue(e.FullPath); // many copy tools write "file.tmp" then rename
        watcher.Error += (_, e) =>
        {
            logger.LogWarning(e.GetException(), "Watcher buffer overflow; rescanning folder");
            foreach (var f in Directory.EnumerateFiles(folder)) Enqueue(f);
        };
        watcher.EnableRaisingEvents = true;

        foreach (var existing in Directory.EnumerateFiles(folder)) Enqueue(existing);
        logger.LogInformation("Watching {Folder}", folder);

        await foreach (var path in candidates.Reader.ReadAllAsync(cancellationToken))
        {
            if (await WaitUntilReadyAsync(path, cancellationToken))
                yield return path;
            else
                seen.TryRemove(path, out _); // vanished; allow re-detection if it comes back
        }
    }

    private static async Task<bool> WaitUntilReadyAsync(string path, CancellationToken cancellationToken)
    {
        long lastSize = -1;
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!File.Exists(path)) return false;

            var size = new FileInfo(path).Length;
            if (size > 0 && size == lastSize && CanOpenExclusively(path))
                return true;

            lastSize = size;
            await Task.Delay(StabilityWindow, cancellationToken);
        }
        return false;
    }

    private static bool CanOpenExclusively(string path)
    {
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }
}
