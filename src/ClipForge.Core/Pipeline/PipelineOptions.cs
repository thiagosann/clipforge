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

    /// <summary>How many source videos are processed in parallel. GPU-bound: keep at 1 unless you have VRAM to spare.</summary>
    public int MaxConcurrentJobs { get; set; } = 1;
}
