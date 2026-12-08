using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClipForge.Infrastructure.Intelligence;

// ---- Messages API wire format (only the fields this app uses) ----

internal sealed record MessagesRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("max_tokens")] int MaxTokens,
    [property: JsonPropertyName("system")] string System,
    [property: JsonPropertyName("messages")] IReadOnlyList<MessageParam> Messages,
    [property: JsonPropertyName("output_config")] OutputConfig OutputConfig);

internal sealed record MessageParam(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

/// <summary>Structured outputs: the API constrains generation to this JSON Schema (no beta header needed).</summary>
internal sealed record OutputConfig([property: JsonPropertyName("format")] OutputFormat Format);

internal sealed record OutputFormat(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("schema")] JsonElement Schema);

internal sealed record MessagesResponse(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("stop_reason")] string? StopReason,
    [property: JsonPropertyName("content")] IReadOnlyList<ContentBlock> Content,
    [property: JsonPropertyName("usage")] Usage Usage);

internal sealed record ContentBlock(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("text")] string? Text);

internal sealed record Usage(
    [property: JsonPropertyName("input_tokens")] int InputTokens,
    [property: JsonPropertyName("output_tokens")] int OutputTokens);

internal sealed record ApiErrorEnvelope([property: JsonPropertyName("error")] ApiError? Error);

internal sealed record ApiError(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("message")] string Message);

// ---- The DTO Claude must return (mirrors HighlightSchema.Json) ----

public sealed record HighlightResponseDto(
    [property: JsonPropertyName("highlights")] IReadOnlyList<HighlightDto> Highlights);

public sealed record HighlightDto(
    [property: JsonPropertyName("start_seconds")] double StartSeconds,
    [property: JsonPropertyName("end_seconds")] double EndSeconds,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("caption")] string Caption,
    [property: JsonPropertyName("hashtags")] IReadOnlyList<string> Hashtags,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("virality_score")] int ViralityScore,
    [property: JsonPropertyName("hook")] string? Hook = null);

internal static class HighlightSchema
{
    // Kept inside the structured-outputs subset: additionalProperties=false, no min/max/length constraints.
    // Range rules (duration, count, score 1-10) are enforced in code by ClaudeHighlightAnalyzer.Validate.
    public static readonly JsonElement Json = JsonDocument.Parse("""
    {
      "type": "object",
      "properties": {
        "highlights": {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "start_seconds":  { "type": "number",  "description": "Cut start, in seconds from the beginning of the source video." },
              "end_seconds":    { "type": "number",  "description": "Cut end, in seconds. Must be greater than start_seconds." },
              "title":          { "type": "string",  "description": "Hook title optimized for retention and search. Max ~70 characters." },
              "caption":        { "type": "string",  "description": "Post description/caption, 1-3 short sentences with a call to action." },
              "hashtags":       { "type": "array", "items": { "type": "string" }, "description": "5-8 hashtags without the # symbol." },
              "reason":         { "type": "string",  "description": "Why this moment works as a short (internal note, not published)." },
              "virality_score": { "type": "integer", "description": "1 to 10." },
              "hook":           { "type": "string",  "description": "The opening sentence of the clip, quoted as spoken, that grabs attention in the first seconds." }
            },
            "required": ["start_seconds", "end_seconds", "title", "caption", "hashtags", "reason", "virality_score", "hook"],
            "additionalProperties": false
          }
        }
      },
      "required": ["highlights"],
      "additionalProperties": false
    }
    """).RootElement.Clone();
}
