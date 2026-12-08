using System.Text;
using System.Text.Json;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Intelligence;

/// <summary>
/// Choosing the clips without API credit. First run: writes <c>PROMPT-PARA-CLAUDE.md</c> (the same editorial brief and
/// transcript the API client would send) and pauses. The person pastes it into Claude in the browser and saves the JSON
/// answer as <c>highlights.json</c> in the same folder. Second run: reads it, applies the same validation as the API flow
/// (length, no overlap, gap, score) and rendering continues.
/// </summary>
public sealed class ManualHighlightAnalyzer(
    IOptions<ClaudeOptions> options,
    ILogger<ManualHighlightAnalyzer> logger) : IHighlightAnalyzer
{
    public const string PromptFileName = "PROMPT-PARA-CLAUDE.md";
    public const string HighlightsFileName = "highlights.json";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ClaudeOptions _options = options.Value;

    public async Task<HighlightAnalysis> AnalyzeAsync(Transcript transcript, int highlightCount, string outputDirectory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        var highlightsPath = Path.Combine(outputDirectory, HighlightsFileName);

        if (!File.Exists(highlightsPath))
        {
            var promptPath = Path.Combine(outputDirectory, PromptFileName);
            await File.WriteAllTextAsync(promptPath, BuildPromptDocument(_options, transcript, highlightCount), new UTF8Encoding(false), cancellationToken);

            throw new AwaitingHighlightsException(
                $"Transcript ready. Open {promptPath}, send it to Claude in the browser, save the JSON answer as {highlightsPath} and run again.");
        }

        var raw = await File.ReadAllTextAsync(highlightsPath, cancellationToken);
        var dto = Parse(raw);

        var highlights = new HighlightValidator(_options, logger).Validate(dto, transcript.Duration, highlightCount);
        if (highlights.Count == 0)
            throw new PipelineException($"{HighlightsFileName} has no usable highlights after validation (check the log for the reasons).");

        return new HighlightAnalysis(highlights, "claude (manual, browser)", 0, 0);
    }

    /// <summary>Accepts the answer as Claude gives it in a chat: plain JSON, or JSON inside a ```json fence, with or without chatter around it.</summary>
    internal static HighlightResponseDto Parse(string raw)
    {
        var start = raw.IndexOf('{');
        var end = raw.LastIndexOf('}');
        if (start < 0 || end <= start)
            throw new PipelineException($"{HighlightsFileName} does not contain a JSON object. Paste only the JSON answer of Claude.");

        try
        {
            var dto = JsonSerializer.Deserialize<HighlightResponseDto>(raw[start..(end + 1)], JsonOptions);
            if (dto?.Highlights is null)
                throw new PipelineException($"{HighlightsFileName} has no \"highlights\" list.");
            if (dto.Highlights.Any(h => h.Title is null || h.Caption is null || h.Hashtags is null || h.Reason is null))
                throw new PipelineException($"{HighlightsFileName}: every highlight needs title, caption, hashtags and reason.");
            return dto;
        }
        catch (JsonException ex)
        {
            throw new PipelineException($"{HighlightsFileName} is not valid JSON for the highlight format: {ex.Message}", ex);
        }
    }

    internal static string BuildPromptDocument(ClaudeOptions options, Transcript transcript, int highlightCount)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Siga as instruções abaixo sobre a transcrição que vem depois delas. A resposta deve ser SOMENTE o JSON do formato indicado, sem texto antes nem depois.");
        sb.AppendLine();
        sb.AppendLine("<instructions>");
        sb.AppendLine(HighlightPrompts.BuildSystemPrompt(options, highlightCount));
        sb.AppendLine("</instructions>");
        sb.AppendLine();
        sb.AppendLine("Formato exato da resposta (um objeto JSON; start_seconds e end_seconds em segundos desde o início do vídeo):");
        sb.AppendLine();
        sb.AppendLine("""
            {
              "highlights": [
                {
                  "start_seconds": 125.4,
                  "end_seconds": 171.9,
                  "title": "Título gancho, até 70 caracteres",
                  "caption": "1 a 3 frases curtas com chamada para ação.",
                  "hashtags": ["negocios", "empreender", "podcast"],
                  "reason": "Por que esse trecho funciona (nota interna).",
                  "virality_score": 9,
                  "hook": "A primeira frase do corte, como foi falada."
                }
              ]
            }
            """);
        sb.AppendLine();
        sb.Append(HighlightPrompts.BuildUserPrompt(transcript));
        return sb.ToString();
    }
}
