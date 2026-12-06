using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Intelligence;

/// <summary>
/// Calls the Claude Messages API with structured outputs, so the response is guaranteed to parse
/// against <see cref="HighlightSchema"/>. Transient failures (429, 5xx, overloaded) are retried by the
/// resilience pipeline registered on the typed HttpClient; this class only handles business validation.
/// </summary>
public sealed class ClaudeHighlightAnalyzer(
    HttpClient httpClient,
    IOptions<ClaudeOptions> options,
    ILogger<ClaudeHighlightAnalyzer> logger) : IHighlightAnalyzer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ClaudeOptions _options = options.Value;

    public async Task<HighlightAnalysis> AnalyzeAsync(Transcript transcript, int highlightCount, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        ArgumentOutOfRangeException.ThrowIfLessThan(highlightCount, 1);

        var request = new MessagesRequest(
            Model: _options.Model,
            MaxTokens: _options.MaxTokens,
            System: BuildSystemPrompt(highlightCount),
            Messages: [new MessageParam("user", BuildUserPrompt(transcript))],
            OutputConfig: new OutputConfig(new OutputFormat("json_schema", HighlightSchema.Json)));

        using var response = await httpClient.PostAsJsonAsync("v1/messages", request, JsonOptions, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);

        var body = await response.Content.ReadFromJsonAsync<MessagesResponse>(JsonOptions, cancellationToken)
                   ?? throw new PipelineException("Claude API returned an empty body.");

        if (body.StopReason is "max_tokens")
            throw new PipelineException($"Claude response was truncated (max_tokens={_options.MaxTokens}). Increase Claude:MaxTokens.");
        if (body.StopReason is "refusal")
            throw new PipelineException("Claude declined to analyze this transcript.");

        // With adaptive thinking the content may contain thinking blocks before the text block.
        var json = body.Content.FirstOrDefault(b => b.Type == "text")?.Text
                   ?? throw new PipelineException("Claude response has no text block.");

        HighlightResponseDto dto;
        try
        {
            dto = JsonSerializer.Deserialize<HighlightResponseDto>(json, JsonOptions)
                  ?? throw new PipelineException("Claude returned null JSON.");
        }
        catch (JsonException ex)
        {
            throw new PipelineException("Claude returned JSON that does not match the highlight schema.", ex);
        }

        var highlights = Validate(dto, transcript.Duration, highlightCount);
        if (highlights.Count == 0)
            throw new PipelineException("Claude returned no usable highlights after validation.");

        return new HighlightAnalysis(highlights, body.Model, body.Usage.InputTokens, body.Usage.OutputTokens);
    }

    /// <summary>
    /// The schema guarantees shape, not semantics. Here we enforce: times inside the video, min/max clip length,
    /// no overlapping cuts, sane scores, clean hashtags, and at most <paramref name="count"/> results.
    /// </summary>
    internal IReadOnlyList<Highlight> Validate(HighlightResponseDto dto, TimeSpan sourceDuration, int count)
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
                ViralityScore = Math.Clamp(item.ViralityScore, 1, 10)
            });

            if (accepted.Count == count) break;
        }

        return accepted;
    }

    internal string BuildSystemPrompt(int highlightCount) =>
        _options.Profile == ContentProfile.Podcast ? BuildPodcastPrompt(highlightCount) : BuildGameplayPrompt(highlightCount);

    private string BuildGameplayPrompt(int highlightCount) => $"""
        You are a short-form video editor for gaming creators. You receive a timestamped transcript of a raw
        gameplay recording (player commentary, voice chat and in-game dialogue mixed together).

        Select the {highlightCount} best moments to publish as vertical Shorts/Reels/TikToks.

        What makes a good moment:
        - A clear hook in the first 2 seconds (a reaction, a surprising line, a question, a fail about to happen).
        - A complete micro-story: setup, escalation, payoff. Do not cut in the middle of a sentence or before the punchline.
        - Strong emotion: laughter, shock, rage, hype, a funny fail or an unexpected success.
        - Understandable without having watched the rest of the session.

        Rules:
        - Each clip must be between {_options.MinClipSeconds} and {_options.MaxClipSeconds} seconds long.
        - Start ~1 second before the hook and end ~1 second after the payoff, aligned to segment boundaries.
        - Clips must not overlap.
        - Use only timestamps that exist in the transcript.
        - Write title, caption and hashtags in {_options.OutputLanguage}. Titles are curiosity-driven, no clickbait lies.
        - Hashtags: mix 2 broad (game/genre), 3-4 niche and 1-2 trending-style tags. No '#' prefix.
        - Ignore lines that look like music lyrics or background noise transcribed by mistake.
        - If fewer than {highlightCount} moments are genuinely good, return fewer rather than padding with weak ones.
        """;

    private string BuildPodcastPrompt(int highlightCount) => $"""
        You are a short-form video editor for podcasts. You receive the timestamped transcript of one long
        episode (often an hour or more) of a conversation between a host and one or more guests. The transcript
        does not label who is speaking: infer turns from context.

        Select up to {highlightCount} moments to publish as vertical Shorts/Reels/TikToks, ranked by potential.

        What makes a good podcast clip:
        - A hook in the first 3 seconds that works with no context: a bold claim, a counter-intuitive fact, a direct
          question, a confession, or the start of a story ("the day I almost lost everything...").
        - One complete idea from start to payoff: an opinion with its reasoning, a story with its ending, a practical
          tip with its result, or a joke with its punchline. The viewer must understand it without the rest of the episode.
        - Emotion or tension: disagreement, surprise, vulnerability, humor, a hard truth, a vivid example.
        - Concrete over abstract: numbers, names of things, specific situations beat generalities.
        - Self-contained language: avoid clips that depend on "as I said before", "that thing we talked about" or a
          topic the viewer has not been introduced to.

        What to avoid:
        - The episode introduction, greetings, sponsor reads, housekeeping ("subscribe", "see you next week"), and the
          closing remarks.
        - Long preambles: start at the sentence where the idea begins, not at the question that led to it, unless the
          question itself is the hook.
        - Small talk, filler, repeated points and tangents that go nowhere.
        - Cutting a sentence in half: start on the first word of a sentence and end after the last word of one.

        Rules:
        - Each clip must be between {_options.MinClipSeconds} and {_options.MaxClipSeconds} seconds long. Prefer
          the full available length when the idea needs it; never trim the payoff to fit.
        - Clips must not overlap and must be at least {_options.MinGapSeconds} seconds apart. Spread them across the
          whole episode instead of taking them all from the same stretch, and cover different topics.
        - Use only timestamps that exist in the transcript, aligned to segment boundaries.
        - Write title, caption and hashtags in {_options.OutputLanguage}. The title states the hook or the question the
          clip answers, in at most 70 characters, with no clickbait that the clip does not deliver.
        - The caption is 1 to 3 short sentences ending with a call to action (follow, comment, share).
        - Hashtags: 2 broad, 3 to 4 niche on the topic of the clip, 1 about the format. No '#' prefix.
        - Ignore transcription errors and repeated filler transcribed by mistake (loops of the same word).
        - If fewer than {highlightCount} moments are genuinely good, return fewer rather than padding with weak ones.
        """;

    private static string BuildUserPrompt(Transcript transcript)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Video duration: {transcript.Duration.TotalSeconds:F1} seconds. Detected language: {transcript.Language}.");
        sb.AppendLine("Transcript (one segment per line, [start-end] in seconds):");
        sb.AppendLine("<transcript>");
        foreach (var s in transcript.Segments)
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{s.Start.TotalSeconds:F2}-{s.End.TotalSeconds:F2}] {s.Text.Trim()}");
        sb.AppendLine("</transcript>");
        return sb.ToString();
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;

        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        string message;
        try { message = JsonSerializer.Deserialize<ApiErrorEnvelope>(raw, JsonOptions)?.Error?.Message ?? raw; }
        catch (JsonException) { message = raw; }

        logger.LogError("Claude API error {Status}: {Message}", (int)response.StatusCode, message);

        // Reached here only after the resilience pipeline exhausted its retries (or for non-transient codes).
        throw response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => new PipelineException("Invalid Anthropic API key. Check Claude:ApiKey."),
            HttpStatusCode.Forbidden => new PipelineException($"Anthropic API key lacks permission: {message}"),
            HttpStatusCode.BadRequest => new PipelineException($"Claude API rejected the request: {message}"),
            _ => new HttpRequestException($"Claude API failed with {(int)response.StatusCode}: {message}", null, response.StatusCode)
        };
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan min, TimeSpan max) =>
        value < min ? min : value > max ? max : value;
}
