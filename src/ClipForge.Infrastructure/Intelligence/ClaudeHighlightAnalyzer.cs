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

    public async Task<HighlightAnalysis> AnalyzeAsync(Transcript transcript, int highlightCount, string outputDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        ArgumentOutOfRangeException.ThrowIfLessThan(highlightCount, 1);

        var request = new MessagesRequest(
            Model: _options.Model,
            MaxTokens: _options.MaxTokens,
            System: HighlightPrompts.BuildSystemPrompt(_options, highlightCount),
            Messages: [new MessageParam("user", HighlightPrompts.BuildUserPrompt(transcript))],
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

        var highlights = new HighlightValidator(_options, logger).Validate(dto, transcript.Duration, highlightCount);
        if (highlights.Count == 0)
            throw new PipelineException("Claude returned no usable highlights after validation.");

        return new HighlightAnalysis(highlights, body.Model, body.Usage.InputTokens, body.Usage.OutputTokens);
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

    // Kept for the unit tests and callers that validate without an HTTP round trip.
    internal IReadOnlyList<Highlight> Validate(HighlightResponseDto dto, TimeSpan sourceDuration, int count) =>
        new HighlightValidator(_options, logger).Validate(dto, sourceDuration, count);

    internal string BuildSystemPrompt(int highlightCount) => HighlightPrompts.BuildSystemPrompt(_options, highlightCount);
}
