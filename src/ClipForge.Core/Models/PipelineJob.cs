namespace ClipForge.Core.Models;

public enum JobStage
{
    Queued,
    ExtractingAudio,
    Transcribing,
    Analyzing,
    Rendering,
    Publishing,
    Completed,

    /// <summary>Manual mode: transcript and prompt are ready, waiting for highlights.json.</summary>
    AwaitingHighlights,
    Failed
}

public sealed class PipelineJob
{
    public Guid Id { get; } = Guid.NewGuid();
    public required string SourcePath { get; init; }
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.UtcNow;
    public JobStage Stage { get; set; } = JobStage.Queued;
    public string? Error { get; set; }
    public List<string> RenderedClips { get; } = [];
}
