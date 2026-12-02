using ClipForge.Core.Models;

namespace ClipForge.Core.Abstractions;

/// <summary>Watches the input folder and yields files that are fully written and safe to open.</summary>
public interface IIngestionSource
{
    IAsyncEnumerable<string> WatchAsync(CancellationToken cancellationToken);
}

/// <summary>Extracts a 16 kHz mono WAV track (the format Whisper expects) from a video.</summary>
public interface IAudioExtractor
{
    Task<string> ExtractSpeechTrackAsync(string videoPath, CancellationToken cancellationToken);
}

public interface ITranscriptionService
{
    Task<Transcript> TranscribeAsync(string audioPath, CancellationToken cancellationToken);
}

/// <summary>Selects the best moments of a transcript. Implemented by the Claude API client.</summary>
public interface IHighlightAnalyzer
{
    Task<HighlightAnalysis> AnalyzeAsync(Transcript transcript, int highlightCount, CancellationToken cancellationToken);
}

public interface IMediaProbe
{
    Task<MediaInfo> ProbeAsync(string videoPath, CancellationToken cancellationToken);
}

public interface IVideoRenderer
{
    Task<RenderResult> RenderVerticalClipAsync(RenderRequest request, IProgress<double>? progress, CancellationToken cancellationToken);
}

public interface ISubtitleBuilder
{
    IReadOnlyList<SubtitleCue> BuildCues(Transcript transcript, TimeSpan clipStart, TimeSpan clipEnd);
}

public sealed record PublishRequest(string VideoPath, Highlight Highlight, DateTimeOffset? ScheduledAt);

public sealed record PublishResult(string Platform, string RemoteId, string? Url);

/// <summary>One implementation per platform (YouTube, TikTok...). Resolved as IEnumerable&lt;IVideoPublisher&gt;.</summary>
public interface IVideoPublisher
{
    string Platform { get; }
    bool IsConfigured { get; }
    Task<PublishResult> PublishAsync(PublishRequest request, CancellationToken cancellationToken);
}

/// <summary>Domain exception for failures that should not be retried (bad input, invalid model output, etc.).</summary>
public class PipelineException(string message, Exception? inner = null) : Exception(message, inner);
