using System.Globalization;
using System.Text.Json;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;

namespace ClipForge.Infrastructure.Video;

public sealed class FfprobeMediaProbe(FfmpegRunner runner) : IMediaProbe
{
    public async Task<MediaInfo> ProbeAsync(string videoPath, CancellationToken cancellationToken)
    {
        var run = await runner.RunFfprobeAsync(
            ["-v", "error", "-select_streams", "v:0",
             "-show_entries", "format=duration:stream=width,height,color_transfer",
             "-of", "json", videoPath],
            cancellationToken);

        if (run.ExitCode != 0)
            throw new PipelineException($"ffprobe failed for '{videoPath}': {LastLines(run.StandardError)}");

        using var doc = JsonDocument.Parse(run.StandardOutput);
        var root = doc.RootElement;

        var duration = double.Parse(root.GetProperty("format").GetProperty("duration").GetString()!, CultureInfo.InvariantCulture);
        var stream = root.GetProperty("streams")[0];
        var transfer = stream.TryGetProperty("color_transfer", out var t) ? t.GetString() : null;

        return new MediaInfo(
            TimeSpan.FromSeconds(duration),
            stream.GetProperty("width").GetInt32(),
            stream.GetProperty("height").GetInt32(),
            // PS5 HDR captures are HEVC PQ (smpte2084) or HLG (arib-std-b67).
            IsHdr: transfer is "smpte2084" or "arib-std-b67");
    }

    internal static string LastLines(string text, int count = 5) =>
        string.Join(Environment.NewLine, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(count));
}
