using ClipForge.Core.Models;
using Microsoft.Extensions.Logging;

namespace ClipForge.Infrastructure.Intelligence;

/// <summary>
/// Business rules applied to whatever the model chose, whether it came from the API or from a person pasting the
/// answer of a chat: the JSON schema guarantees shape, not semantics.
/// </summary>
internal sealed class HighlightValidator(ClaudeOptions _options, ILogger logger)
{
    /// <summary>
    /// The schema guarantees shape, not semantics. Here we enforce: times inside the video, min/max clip length,
    /// no overlapping cuts, sane scores, clean hashtags, and at most <paramref name="count"/> results.
    /// </summary>
    public IReadOnlyList<Highlight> Validate(HighlightResponseDto dto, TimeSpan sourceDuration, int count)
    {
        var min = TimeSpan.FromSeconds(_options.MinClipSeconds);
        var max = TimeSpan.FromSeconds(_options.MaxClipSeconds);
        var gap = TimeSpan.FromSeconds(_options.MinGapSeconds);
        var accepted = new List<Highlight>();

        foreach (var item in dto.Highlights.OrderByDescending(h => h.ViralityScore))
        {
            if (!double.IsFinite(item.StartSeconds) || !double.IsFinite(item.EndSeconds) || item.EndSeconds <= item.StartSeconds)
            {
                logger.LogWarning("Discarding highlight with invalid range {Start}-{End}", item.StartSeconds, item.EndSeconds);
                continue;
            }

            var start = Clamp(TimeSpan.FromSeconds(item.StartSeconds), TimeSpan.Zero, sourceDuration);
            var end = Clamp(TimeSpan.FromSeconds(item.EndSeconds), TimeSpan.Zero, sourceDuration);

            if (end - start > max) end = start + max;
            if (end - start < min)
            {
                // Pad symmetrically to reach the minimum length, staying inside the video.
                var missing = (min - (end - start)) / 2;
                start = Clamp(start - missing, TimeSpan.Zero, sourceDuration);
                end = Clamp(start + min, TimeSpan.Zero, sourceDuration);
                if (end - start < min) start = Clamp(end - min, TimeSpan.Zero, sourceDuration); // near the end of the video
            }

            if (end - start < min)
            {
                logger.LogWarning("Discarding highlight '{Title}': source too short for minimum clip length", item.Title);
                continue;
            }

            if (accepted.Any(a => start < a.EndTime + gap && end > a.StartTime - gap))
            {
                logger.LogWarning("Discarding highlight '{Title}': overlaps or is closer than {Gap}s to a better one", item.Title, _options.MinGapSeconds);
                continue;
            }

            accepted.Add(new Highlight
            {
                Rank = accepted.Count + 1,
                StartTime = start,
                EndTime = end,
                Title = item.Title.Trim(),
                Caption = item.Caption.Trim(),
                Hashtags = item.Hashtags
                    .Select(h => h.Trim().TrimStart('#').Replace(" ", ""))
                    .Where(h => h.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(10)
                    .ToList(),
                Reason = item.Reason.Trim(),
                Hook = item.Hook?.Trim() ?? "",
                ViralityScore = Math.Clamp(item.ViralityScore, 1, 10)
            });

            if (accepted.Count == count) break;
        }

        return accepted;
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan min, TimeSpan max) =>
        value < min ? min : value > max ? max : value;
}
