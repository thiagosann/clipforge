namespace ClipForge.Core.Models;

public enum VerticalLayout
{
    /// <summary>Center crop to 9:16. Loses ~68% of a 16:9 frame; good for face-cam / centered action.</summary>
    CenterCrop,

    /// <summary>Full 16:9 frame centered over a blurred, zoomed copy of itself. Usually better for gameplay (HUD/minimap stay visible).</summary>
    BlurredBackground
}

public sealed record SubtitleCue(TimeSpan Start, TimeSpan End, string Text);

public sealed record RenderRequest
{
    public required string SourcePath { get; init; }
    public required string OutputPath { get; init; }
    public required TimeSpan StartTime { get; init; }
    public required TimeSpan EndTime { get; init; }

    /// <summary>Cues relative to the start of the clip (0 = StartTime in the source).</summary>
    public IReadOnlyList<SubtitleCue> Subtitles { get; init; } = [];

    public VerticalLayout Layout { get; init; } = VerticalLayout.BlurredBackground;
}

public sealed record RenderResult(string OutputPath, TimeSpan Duration, long FileSizeBytes, string EncoderUsed);

public sealed record MediaInfo(TimeSpan Duration, int Width, int Height, bool IsHdr);
