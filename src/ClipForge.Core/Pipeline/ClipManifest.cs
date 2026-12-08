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
/// machine-readable), <c>APROVACAO.csv</c> (one row per clip for the approver to mark ok or ajustar before anything
/// is posted) and <c>transcricao.txt</c> (to audit what the model saw). Output folder only; never git.
/// </summary>
public static class ClipManifest
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public const string ApprovalFileName = "APROVACAO.csv";

    /// <summary>Marker the model puts on legal claims it could not source; mirrored here so Core does not depend on Infrastructure.</summary>
    public const string ToConfirmMarker = "[A CONFIRMAR]";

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
                hook = i.Highlight.Hook,
                reason = i.Highlight.Reason,
                sizeBytes = i.FileSizeBytes
            })
        }, JsonOptions);
        await File.WriteAllTextAsync(Path.Combine(outputDir, "clips.json"), json, new UTF8Encoding(false), cancellationToken);

        // UTF-8 with BOM and ';' so it opens straight in Excel (pt-BR) with accents intact.
        await File.WriteAllTextAsync(Path.Combine(outputDir, ApprovalFileName),
            BuildApprovalCsv(items), new UTF8Encoding(true), cancellationToken);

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
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"> **Nada é postado sozinho.** Antes de publicar, o aprovador marca `ok` ou `ajustar` em cada corte no `{ApprovalFileName}`.");
        var pending = items.Count(i => NeedsConfirmation(i.Highlight));
        if (pending > 0)
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"> {pending} corte(s) têm afirmação marcada {ToConfirmMarker}: confirme a fonte ou reescreva antes de aprovar.");

        foreach (var item in items)
        {
            var h = item.Highlight;
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"## {h.Rank}. {h.Title}");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **Arquivo:** `{item.FileName}` ({h.Duration.TotalSeconds:F0} s, {item.FileSizeBytes / 1024.0 / 1024.0:F1} MB)");
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **No vídeo original:** {Clock(h.StartTime)} a {Clock(h.EndTime)}");
            if (h.Hook.Length > 0)
                sb.AppendLine(CultureInfo.InvariantCulture, $"- **Frase-gancho:** \"{h.Hook}\"");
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

    /// <summary>
    /// One row per clip with what the approver must check (title, start/end, hook, caption) and two empty columns to
    /// fill in: <c>decisao</c> (ok / ajustar) and <c>observacao</c>.
    /// </summary>
    public static string BuildApprovalCsv(IReadOnlyList<ClipManifestItem> items)
    {
        var sb = new StringBuilder();
        sb.AppendLine("corte;arquivo;inicio;fim;titulo;frase_gancho;legenda;hashtags;a_confirmar;decisao (ok/ajustar);observacao");
        foreach (var item in items)
        {
            var h = item.Highlight;
            string[] cells =
            [
                h.Rank.ToString(CultureInfo.InvariantCulture),
                item.FileName,
                Clock(h.StartTime),
                Clock(h.EndTime),
                h.Title,
                h.Hook,
                h.Caption,
                string.Join(' ', h.Hashtags.Select(t => "#" + t)),
                NeedsConfirmation(h) ? "sim" : "",
                "",
                ""
            ];
            sb.AppendLine(string.Join(';', cells.Select(Csv)));
        }
        return sb.ToString();
    }

    internal static bool NeedsConfirmation(Highlight h) =>
        new[] { h.Title, h.Hook, h.Caption }.Any(s => s.Contains(ToConfirmMarker, StringComparison.OrdinalIgnoreCase));

    private static string Csv(string value)
    {
        var flat = value.Replace("\r", "").Replace('\n', ' ');
        return flat.IndexOfAny([';', '"']) >= 0 ? "\"" + flat.Replace("\"", "\"\"") + "\"" : flat;
    }

    private static string Clock(TimeSpan t) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}");
}
