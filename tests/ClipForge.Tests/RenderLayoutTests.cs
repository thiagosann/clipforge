using System.Diagnostics;
using ClipForge.Core.Models;
using ClipForge.Infrastructure.Video;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClipForge.Tests;

public class RenderLayoutTests
{
    private static readonly FfmpegOptions Defaults = new();

    [Fact]
    public void Subject_crop_centers_a_9x16_window_on_the_subject_and_clamps_to_the_frame()
    {
        var graph = FfmpegVideoRenderer.BuildFilterGraph(Defaults, VerticalLayout.SubjectCrop, isHdr: false, subtitleFile: null, subjectCenterX: 0.25);

        Assert.Contains("crop='min(iw,ih*9/16)':ih:'max(0,min(iw-min(iw,ih*9/16),iw*0.25-min(iw,ih*9/16)/2))':0", graph);
        Assert.Contains("scale=1080:1920", graph);
        Assert.EndsWith("[base]null[vout]", graph);
    }

    [Fact]
    public void Subject_crop_uses_invariant_culture_for_the_center()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pt-BR");
        try
        {
            var graph = FfmpegVideoRenderer.BuildFilterGraph(Defaults, VerticalLayout.SubjectCrop, false, null, 0.3333);
            Assert.Contains("iw*0.3333-", graph);
        }
        finally { Thread.CurrentThread.CurrentCulture = previous; }
    }

    [Fact]
    public void Preview_gif_is_short_small_and_loops()
    {
        var args = FfmpegVideoRenderer.BuildPreviewGifArgs(Defaults, "c.mp4", "c.gif", TimeSpan.FromSeconds(6));

        Assert.Equal(["-t", "6", "-i", "c.mp4"], args.Take(4));
        Assert.Contains(args, a => a.StartsWith("fps=12,scale=360:-2", StringComparison.Ordinal) && a.Contains("palettegen") && a.Contains("paletteuse"));
        Assert.Equal("c.gif", args[^1]);
        Assert.Contains("-loop", args);
    }

    /// <summary>
    /// Real ffmpeg, opt-in (CLIPFORGE_FFMPEG_TESTS=1): renders a synthetic 16:9 clip with SubjectCrop and checks the
    /// 1080x1920 output and its preview GIF. Skipped silently on machines without ffmpeg.
    /// </summary>
    [Fact]
    public async Task Real_ffmpeg_renders_subject_crop_and_preview_gif()
    {
        if (Environment.GetEnvironmentVariable("CLIPFORGE_FFMPEG_TESTS") != "1") return;

        var dir = Path.Combine(Path.GetTempPath(), "clipforge-render-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var source = Path.Combine(dir, "src.mp4");
            Run("ffmpeg", $"-y -f lavfi -i testsrc2=size=1280x720:rate=30 -f lavfi -i sine=frequency=440 -t 8 -c:v libx264 -c:a aac -shortest \"{source}\"");

            var o = new FfmpegOptions { WorkFolder = Path.Combine(dir, "work"), PreferHardwareEncoder = false };
            var opts = Options.Create(o);
            var runner = new FfmpegRunner(opts, NullLogger<FfmpegRunner>.Instance);
            var probe = new FfprobeMediaProbe(runner);
            var renderer = new FfmpegVideoRenderer(runner, probe, opts, NullLogger<FfmpegVideoRenderer>.Instance);

            var result = await renderer.RenderVerticalClipAsync(new RenderRequest
            {
                SourcePath = source,
                OutputPath = Path.Combine(dir, "out", "01_teste.mp4"),
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(7),
                Layout = VerticalLayout.SubjectCrop,
                SubjectCenterX = 0.2,
                Subtitles = [new SubtitleCue(TimeSpan.Zero, TimeSpan.FromSeconds(2), "Teste de legenda")]
            }, null, CancellationToken.None);

            var size = Run("ffprobe", $"-v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0 \"{result.OutputPath}\"").Trim();
            Assert.Equal("1080,1920", size);
            Assert.NotNull(result.PreviewGifPath);
            Assert.True(new FileInfo(result.PreviewGifPath!).Length > 0);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    private static string Run(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var output = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output;
    }
}
