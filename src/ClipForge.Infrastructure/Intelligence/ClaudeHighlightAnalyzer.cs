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

            if (accepted.Any(a => start < a.EndTime && end > a.StartTime))
            {
                logger.LogWarning("Discarding overlapping highlight '{Title}'", item.Title);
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

    private string BuildSystemPrompt(int highlightCount) => $"""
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
