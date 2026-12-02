using System.Globalization;
using System.Text;
using CliWrap;
using ClipForge.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Video;

public sealed record FfmpegRun(int ExitCode, string StandardOutput, string StandardError);

/// <summary>Thin async wrapper over the ffmpeg/ffprobe CLIs, with cancellation (kills the process) and progress parsing.</summary>
public sealed class FfmpegRunner(IOptions<FfmpegOptions> options, ILogger<FfmpegRunner> logger)
{
    private readonly FfmpegOptions _options = options.Value;

    public Task<FfmpegRun> RunFfprobeAsync(IReadOnlyList<string> args, CancellationToken cancellationToken) =>
        RunAsync(_options.FfprobePath, args, workingDirectory: null, totalDuration: null, progress: null, cancellationToken);

    /// <param name="workingDirectory">Lets filters reference files by bare name (avoids Windows path escaping in -vf).</param>
    public Task<FfmpegRun> RunFfmpegAsync(
        IReadOnlyList<string> args,
        string? workingDirectory,
        TimeSpan? totalDuration,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var fullArgs = new List<string> { "-hide_banner", "-nostdin", "-y", "-progress", "pipe:1", "-nostats" };
        fullArgs.AddRange(args);
        return RunAsync(_options.FfmpegPath, fullArgs, workingDirectory, totalDuration, progress, cancellationToken);
    }

    private async Task<FfmpegRun> RunAsync(
        string executable,
        IReadOnlyList<string> args,
        string? workingDirectory,
        TimeSpan? totalDuration,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        var command = Cli.Wrap(executable)
            .WithArguments(args)
            .WithValidation(CommandResultValidation.None)
            .WithStandardOutputPipe(PipeTarget.ToDelegate(line =>
            {
                stdout.AppendLine(line);
                ReportProgress(line, totalDuration, progress);
            }))
            .WithStandardErrorPipe(PipeTarget.ToStringBuilder(stderr));

        if (workingDirectory is not null)
            command = command.WithWorkingDirectory(workingDirectory);

        logger.LogDebug("Running {Exe} {Args}", Path.GetFileName(executable), string.Join(' ', args));

        try
        {
            // CliWrap kills the process tree when the token is cancelled.
            var result = await command.ExecuteAsync(cancellationToken);
            return new FfmpegRun(result.ExitCode, stdout.ToString(), stderr.ToString());
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new PipelineException($"Could not start '{executable}'. Install FFmpeg or set Ffmpeg:BinariesFolder.", ex);
        }
    }

    private static void ReportProgress(string line, TimeSpan? total, IProgress<double>? progress)
    {
        if (progress is null || total is not { TotalMilliseconds: > 0 } duration) return;
        if (!line.StartsWith("out_time_us=", StringComparison.Ordinal)) return;

        if (long.TryParse(line.AsSpan("out_time_us=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us) && us >= 0)
            progress.Report(Math.Clamp(us / 1000.0 / duration.TotalMilliseconds, 0, 1));
    }
}
