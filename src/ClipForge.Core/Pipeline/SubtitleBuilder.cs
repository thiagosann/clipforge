using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;

namespace ClipForge.Core.Pipeline;

/// <summary>
/// Splits transcript segments into short "karaoke-style" cues (a few words each), which is the
/// caption style that performs best on Shorts/Reels/TikTok. Timing inside a segment is interpolated
/// proportionally to character count; swap for Whisper token timestamps if you need word-exact timing.
/// </summary>
public sealed class SubtitleBuilder(int maxWordsPerCue = 3) : ISubtitleBuilder
{
    public IReadOnlyList<SubtitleCue> BuildCues(Transcript transcript, TimeSpan clipStart, TimeSpan clipEnd)
    {
        var cues = new List<SubtitleCue>();

        foreach (var segment in transcript.GetSegmentsWithin(clipStart, clipEnd))
        {
            var words = segment.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (words.Length == 0) continue;

            var totalChars = words.Sum(w => w.Length);
            var segmentTicks = (segment.End - segment.Start).Ticks;
            var cursor = segment.Start;

            foreach (var chunk in words.Chunk(maxWordsPerCue))
            {
                var share = (double)chunk.Sum(w => w.Length) / totalChars;
                var chunkEnd = cursor + TimeSpan.FromTicks((long)(segmentTicks * share));

                // Clip to the cut window and rebase to clip-relative time.
                var start = Max(cursor, clipStart) - clipStart;
                var end = Min(chunkEnd, clipEnd) - clipStart;

                if (end > start)
                    cues.Add(new SubtitleCue(start, end, string.Join(' ', chunk)));

                cursor = chunkEnd;
            }
        }

        return cues;
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
