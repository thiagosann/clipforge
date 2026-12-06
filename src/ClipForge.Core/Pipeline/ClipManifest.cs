using System.Globalization;
using System.Text;
using System.Text.Json;
using ClipForge.Core.Models;

namespace ClipForge.Core.Pipeline;

/// <summary>One rendered clip plus the publishing metadata chosen for it.</summary>
public sealed record ClipManifestItem(Highlight Highlight, string FileName, long FileSizeBytes);

/// <summary>
/// Writes, next to the rendered clips, everything needed to post them by hand while auto-publishing is not
/// available: <c>PUBLICAR.md</c> (title, caption and hashtags to copy and paste), <c>clips.json</c> (same data,
/// machine-readable) and <c>transcricao.txt</c> (to audit what the model saw). Output folder only; never git.
/// </summary>
public static class ClipManifest
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static async Task WriteAsync(
        string outputDir, string sourceFileName, Transcript transcript, string modelId,
        IReadOnlyList<ClipManifestItem> items, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDir);

        await File.WriteAllTextAsync(Path.Combine(outputDir, "PUBLICAR.md"),
            BuildMarkdown(sourceFileName, transcript, modelId, items), new UTF8Encoding(false), cancellationToken);

        var json = JsonSerializer.Serialize(new
        {
            source = sourceFileName,
            sourceDurationSeconds = Math.Round(transcript.Duration.TotalSeconds, 1),
            model = modelId,
            clips = items.Select(i => new
            {
                rank = i.Highlight.Rank,
                file = i.FileName,
                startSeconds = Math.Round(i.Highlight.StartTime.TotalSeconds, 2),
                endSeconds = Math.Round(i.Highlight.EndTime.TotalSeconds, 2),
                durationSeconds = Math.Round(i.Highlight.Duration.TotalSeconds, 1),
                viralityScore = i.Highlight.ViralityScore,
                title = i.Highlight.Title,
                caption = i.Highlight.Caption,
                hashtags = i.Highlight.Hashtags,
                reason = i.Highlight.Reason,
                sizeBytes = i.FileSizeBytes
            })
        }, JsonOptions);
        await File.WriteAllTextAsync(Path.Combine(outputDir, "clips.json"), json, new UTF8Encoding(false), cancellationToken);

        await File.WriteAllLinesAsync(Path.Combine(outputDir, "transcricao.txt"),
            transcript.Segments.Select(s => string.Create(CultureInfo.InvariantCulture, $"[{Clock(s.Start)} - {Clock(s.End)}] {s.Text}")),
            new UTF8Encoding(false), cancellationToken);
    }

    internal static string BuildMarkdown(string sourceFileName, Transcript transcript, string modelId, IReadOnlyList<ClipManifestItem> items)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"# Cortes de {sourceFileName}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"{items.Count} cortes de um vídeo de {Clock(transcript.Duration)}, escolhidos por {modelId}. Do mais forte ao mais fraco.");
        sb.AppendLine("Cada arquivo é 9:16 com legenda queimada, pronto para Shorts, Reels e TikTok.");

        foreach (var item in items)
        {
            var h = item.Highlight;
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"## {h.Rank}. {h.Title}");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Arquivo:** `{item.FileName}` ({h.Duration.TotalSeconds:F0} s, {item.FileSizeBytes / 1024.0 / 1024.0:F1} MB)");
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **No vídeo original:** {Clock(h.StartTime)} a {Clock(h.EndTime)}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Nota de potencial:** {h.ViralityScore}/10");
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Por que funciona:** {h.Reason}");
            sb.AppendLine();
            sb.AppendLine("Legenda para colar:");
            sb.AppendLine();
            sb.AppendLine("```");
            sb.AppendLine(h.Caption);
            sb.AppendLine();
            sb.AppendLine(string.Join(' ', h.Hashtags.Select(t => "#" + t)));
            sb.AppendLine("```");
        }

        return sb.ToString();
    }

    private static string Clock(TimeSpan t) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}");
}
