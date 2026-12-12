using System.Globalization;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Video;

/// <summary>
/// Cuts a highlight, converts it to 1080x1920 (9:16), tone-maps HDR to SDR when needed, burns styled
/// captions and encodes with NVENC (falling back to libx264 if the GPU encoder is unavailable).
/// </summary>
public sealed class FfmpegVideoRenderer(
    FfmpegRunner runner,
    IMediaProbe mediaProbe,
    IOptions<FfmpegOptions> options,
    ILogger<FfmpegVideoRenderer> logger) : IVideoRenderer
{
    private readonly FfmpegOptions _options = options.Value;

    // Remembered after the first NVENC failure so we don't pay for a failed attempt on every clip.
    private static volatile bool _hardwareEncoderUnavailable;

    public async Task<RenderResult> RenderVerticalClipAsync(RenderRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.EndTime <= request.StartTime)
            throw new ArgumentException("EndTime must be greater than StartTime.", nameof(request));
        if (!File.Exists(request.SourcePath))
            throw new FileNotFoundException("Source video not found.", request.SourcePath);

        var media = await mediaProbe.ProbeAsync(request.SourcePath, cancellationToken);
        var duration = request.EndTime - request.StartTime;

        // Each render gets its own scratch folder: ffmpeg runs inside it so the subtitle filter can use a bare file name.
        var scratch = Path.Combine(_options.WorkFolder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(request.OutputPath))!);

        try
        {
            const string subtitleFile = "captions.ass";
            var hasSubtitles = request.Subtitles.Count > 0;
            if (hasSubtitles)
                await AssSubtitleWriter.WriteAsync(Path.Combine(scratch, subtitleFile), request.Subtitles, _options, cancellationToken);

            var layout = request.Layout;
            if (layout == VerticalLayout.SubjectCrop && request.SubjectCenterX is null)
                layout = VerticalLayout.BlurredBackground; // unknown position: never crop blindly
            var filterGraph = BuildFilterGraph(_options, layout, media.IsHdr, hasSubtitles ? subtitleFile : null, request.SubjectCenterX);

            var useHardware = _options.PreferHardwareEncoder && !_hardwareEncoderUnavailable;
            var run = await EncodeAsync(request, filterGraph, duration, useHardware, scratch, progress, cancellationToken);

            if (run.ExitCode != 0 && useHardware)
            {
                logger.LogWarning("NVENC encode failed, retrying with libx264. ffmpeg said: {Error}", FfprobeMediaProbe.LastLines(run.StandardError, 3));
                _hardwareEncoderUnavailable = true;
                useHardware = false;
                run = await EncodeAsync(request, filterGraph, duration, useHardware, scratch, progress, cancellationToken);
            }

            if (run.ExitCode != 0)
                throw new PipelineException($"ffmpeg render failed: {FfprobeMediaProbe.LastLines(run.StandardError)}");

            var output = new FileInfo(request.OutputPath);
            if (!output.Exists || output.Length == 0)
                throw new PipelineException("ffmpeg reported success but produced no output file.");

            var gif = _options.PreviewGif ? await TryWritePreviewGifAsync(output.FullName, duration, cancellationToken) : null;

            return new RenderResult(output.FullName, duration, output.Length, useHardware ? "h264_nvenc" : "libx264", gif);
        }
        catch
        {
            TryDelete(request.OutputPath); // never leave a half-written clip behind
            throw;
        }
        finally
        {
            TryDeleteDirectory(scratch);
        }
    }

    private Task<FfmpegRun> EncodeAsync(
        RenderRequest request, string filterGraph, TimeSpan duration, bool useHardware,
        string workingDirectory, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            // -ss before -i: fast keyframe seek; since we re-encode, the cut is still frame-accurate
            // and output timestamps start at 0, which is what the clip-relative subtitles expect.
            "-ss", Seconds(request.StartTime),
            "-i", Path.GetFullPath(request.SourcePath),
            "-t", Seconds(duration),
            "-filter_complex", filterGraph,
            "-map", "[vout]",
            "-map", "0:a:0?",
        };

        args.AddRange(useHardware
            ? ["-c:v", "h264_nvenc", "-preset", "p5", "-tune", "hq", "-rc", "vbr", "-cq", "21", "-b:v", "0", "-maxrate", "16M", "-bufsize", "32M"]
            : ["-c:v", "libx264", "-preset", "medium", "-crf", "20"]);

        args.AddRange(
        [
            "-profile:v", "high",
            "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000",
            "-movflags", "+faststart",
            Path.GetFullPath(request.OutputPath)
        ]);

        return runner.RunFfmpegAsync(args, workingDirectory, duration, progress, cancellationToken);
    }

    /// <summary>Small looping GIF of the start of the rendered clip (the hook), with its own palette so it stays sharp.</summary>
    private async Task<string?> TryWritePreviewGifAsync(string clipPath, TimeSpan clipDuration, CancellationToken cancellationToken)
    {
        var gifPath = Path.ChangeExtension(clipPath, ".gif");
        try
        {
            var seconds = TimeSpan.FromSeconds(Math.Min(_options.PreviewGifSeconds, clipDuration.TotalSeconds));
            var run = await runner.RunFfmpegAsync(BuildPreviewGifArgs(_options, clipPath, gifPath, seconds),
                Path.GetDirectoryName(clipPath)!, seconds, progress: null, cancellationToken);
            if (run.ExitCode == 0 && File.Exists(gifPath)) return gifPath;

            logger.LogWarning("Preview GIF failed for {Clip}: {Error}", clipPath, FfprobeMediaProbe.LastLines(run.StandardError, 3));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Preview GIF failed for {Clip}", clipPath);
        }
        TryDelete(gifPath);
        return null;
    }

    internal static IReadOnlyList<string> BuildPreviewGifArgs(FfmpegOptions o, string clipPath, string gifPath, TimeSpan seconds) =>
    [
        "-t", Seconds(seconds),
        "-i", clipPath,
        "-filter_complex",
        $"fps={o.PreviewGifFrameRate},scale={o.PreviewGifWidth}:-2:flags=lanczos,split[a][b];[a]palettegen=max_colors=128:stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4",
        "-loop", "0",
        "-an",
        gifPath
    ];

    internal static string BuildFilterGraph(FfmpegOptions _options, VerticalLayout layout, bool isHdr, string? subtitleFile, double? subjectCenterX = null)
    {
        var w = _options.OutputWidth;
        var h = _options.OutputHeight;

        // PS5 HDR captures look washed out if encoded straight to SDR H.264. Requires an ffmpeg build with libzimg (zscale).
        var toneMap = isHdr
            ? "zscale=t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,tonemap=tonemap=hable:desat=0,zscale=t=bt709:m=bt709:r=tv,format=yuv420p,"
            : "";

        var fps = $"fps='min(source_fps,{_options.MaxFrameRate})',";
        var head = $"[0:v]{toneMap}{fps}setsar=1";

        var body = layout switch
        {
            VerticalLayout.CenterCrop =>
                $"{head},crop='min(iw,ih*9/16)':ih,scale={w}:{h}:flags=lanczos[base]",

            // Crop a 9:16 window whose center is at subjectCenterX of the width, clamped so it never leaves the frame.
            VerticalLayout.SubjectCrop =>
                $"{head},crop='min(iw,ih*9/16)':ih:'max(0,min(iw-min(iw,ih*9/16),iw*{(subjectCenterX ?? 0.5).ToString("0.####", CultureInfo.InvariantCulture)}-min(iw,ih*9/16)/2))':0,scale={w}:{h}:flags=lanczos[base]",

            VerticalLayout.BlurredBackground =>
                $"{head},split=2[bgsrc][fgsrc];" +
                $"[bgsrc]scale={w}:{h}:force_original_aspect_ratio=increase,crop={w}:{h},boxblur=20:2,eq=brightness=-0.08[bg];" +
                $"[fgsrc]scale={w}:-2:flags=lanczos[fg];" +
                "[bg][fg]overlay=(W-w)/2:(H-h)/2[base]",

            _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, null)
        };

        var tail = subtitleFile is null
            ? ";[base]null[vout]"
            : $";[base]ass={subtitleFile}[vout]";

        return body + tail;
    }

    private static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch (IOException) { }
    }
}
