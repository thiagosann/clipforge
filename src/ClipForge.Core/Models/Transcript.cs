namespace ClipForge.Core.Models;

/// <summary>A single timed speech segment produced by the transcription engine.</summary>
public sealed record TranscriptSegment(int Index, TimeSpan Start, TimeSpan End, string Text);

/// <summary>Full transcription of a source video.</summary>
public sealed record Transcript(string Language, TimeSpan Duration, IReadOnlyList<TranscriptSegment> Segments)
{
    public bool IsEmpty => Segments.Count == 0 || Segments.All(s => string.IsNullOrWhiteSpace(s.Text));

    /// <summary>Segments overlapping a time window, used to build subtitles for a cut.</summary>
    public IEnumerable<TranscriptSegment> GetSegmentsWithin(TimeSpan start, TimeSpan end) =>
        Segments.Where(s => s.End > start && s.Start < end);
}
