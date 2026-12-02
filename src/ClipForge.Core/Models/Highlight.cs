namespace ClipForge.Core.Models;

/// <summary>A moment selected by the intelligence layer, already validated against the source duration.</summary>
public sealed record Highlight
{
    public required int Rank { get; init; }
    public required TimeSpan StartTime { get; init; }
    public required TimeSpan EndTime { get; init; }
    public required string Title { get; init; }
    public required string Caption { get; init; }
    public required IReadOnlyList<string> Hashtags { get; init; }
    public required string Reason { get; init; }
    public required int ViralityScore { get; init; }

    public TimeSpan Duration => EndTime - StartTime;
}

public sealed record HighlightAnalysis(IReadOnlyList<Highlight> Highlights, string ModelId, int InputTokens, int OutputTokens);
