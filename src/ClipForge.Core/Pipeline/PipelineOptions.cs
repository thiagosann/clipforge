using ClipForge.Core.Models;

namespace ClipForge.Core.Pipeline;

public sealed class PipelineOptions
{
    public const string SectionName = "Pipeline";

    public string InputFolder { get; set; } = "";
    public string OutputFolder { get; set; } = "";
    public int HighlightCount { get; set; } = 3;
    public VerticalLayout Layout { get; set; } = VerticalLayout.BlurredBackground;
    public bool AutoPublish { get; set; }

    /// <summary>
    /// SubjectCrop with a fixed camera: horizontal center of the speaker in the frame, 0 (left) to 1 (right).
    /// Empty = no fixed position; without a detector the clips keep the blurred-background layout.
    /// </summary>
    public double? SubjectCenterX { get; set; }

    /// <summary>Api: the Claude API picks the clips. Manual: write PROMPT-PARA-CLAUDE.md and read highlights.json (no API credit needed).</summary>
    public AnalysisMode AnalysisMode { get; set; } = AnalysisMode.Api;

    /// <summary>How many source videos are processed in parallel. GPU-bound: keep at 1 unless you have VRAM to spare.</summary>
    public int MaxConcurrentJobs { get; set; } = 1;
}
