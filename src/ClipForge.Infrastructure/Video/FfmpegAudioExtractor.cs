using ClipForge.Core.Abstractions;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Video;

public sealed class FfmpegAudioExtractor(FfmpegRunner runner, IOptions<FfmpegOptions> options) : IAudioExtractor
{
    public async Task<string> ExtractSpeechTrackAsync(string videoPath, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(options.Value.WorkFolder);
        var wavPath = Path.Combine(options.Value.WorkFolder, $"{Guid.NewGuid():N}.wav");

        // Whisper expects 16 kHz mono PCM. The band-pass trims rumble/explosions and hiss to help speech detection.
        var run = await runner.RunFfmpegAsync(
            ["-i", videoPath, "-vn", "-af", "highpass=f=80,lowpass=f=8000", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", wavPath],
            workingDirectory: null, totalDuration: null, progress: null, cancellationToken);

        if (run.ExitCode != 0 || !File.Exists(wavPath))
            throw new PipelineException($"Audio extraction failed: {FfprobeMediaProbe.LastLines(run.StandardError)}");

        return wavPath;
    }
}
