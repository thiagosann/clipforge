using System.Text;
using System.Text.Json;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Pipeline;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure.Publishing;

public enum UploadOutcome { WouldUpload, Uploaded, AlreadyUploaded, NotApproved, PendingClaim, FileMissing, Failed }

public sealed record UploadReport(int Rank, string FileName, UploadOutcome Outcome, string? VideoId = null, string? Detail = null);

/// <summary>
/// Sends to YouTube, as PRIVATE videos, only the clips the approver marked "ok" in APROVACAO.csv. Uses the title,
/// caption and hashtags as they are in the sheet (the approver may have edited them). Keeps YOUTUBE.json in the
/// episode folder so a second run never uploads the same clip twice. Does nothing unless YouTube:Enabled is true.
/// </summary>
public sealed class ApprovedClipPublisher(IYouTubeUploader uploader, IOptions<YouTubeOptions> options, ILogger<ApprovedClipPublisher> logger)
{
    public const string LogFileName = "YOUTUBE.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <param name="dryRun">Only report what would be sent (works with YouTube:Enabled = false; nothing leaves the machine).</param>
    public async Task<IReadOnlyList<UploadReport>> PublishApprovedAsync(string episodeFolder, CancellationToken cancellationToken, bool dryRun = false)
    {
        if (!dryRun && !options.Value.Enabled)
            throw new PipelineException("Envio ao YouTube desligado (YouTube:Enabled = false). Nada foi enviado.");

        var sheetPath = Path.Combine(episodeFolder, ClipManifest.ApprovalFileName);
        if (!File.Exists(sheetPath))
            throw new PipelineException($"{ClipManifest.ApprovalFileName} não encontrado em {episodeFolder}.");

        var logPath = Path.Combine(episodeFolder, LogFileName);
        var log = File.Exists(logPath)
            ? JsonSerializer.Deserialize<List<UploadLogEntry>>(await File.ReadAllTextAsync(logPath, cancellationToken)) ?? []
            : [];

        var reports = new List<UploadReport>();
        foreach (var row in ApprovalSheet.Read(sheetPath).OrderBy(r => r.Rank))
        {
            var report = await PublishOneAsync(episodeFolder, row, log, dryRun, cancellationToken);
            reports.Add(report);
            if (report.Outcome == UploadOutcome.Uploaded)
            {
                log.Add(new UploadLogEntry(row.Rank, row.FileName, report.VideoId!, DateTimeOffset.Now));
                // Saved after every upload: if the run stops halfway, the next one resumes without duplicates.
                await File.WriteAllTextAsync(logPath, JsonSerializer.Serialize(log, JsonOptions), new UTF8Encoding(false), cancellationToken);
            }
        }
        return reports;
    }

    private async Task<UploadReport> PublishOneAsync(string folder, ApprovalRow row, List<UploadLogEntry> log, bool dryRun, CancellationToken cancellationToken)
    {
        if (!row.IsApproved)
            return new UploadReport(row.Rank, row.FileName, UploadOutcome.NotApproved);
        if (row.HasPendingClaim)
            return new UploadReport(row.Rank, row.FileName, UploadOutcome.PendingClaim, Detail: $"ainda tem {ClipManifest.ToConfirmMarker}");
        if (log.FirstOrDefault(e => e.File.Equals(row.FileName, StringComparison.OrdinalIgnoreCase)) is { } done)
            return new UploadReport(row.Rank, row.FileName, UploadOutcome.AlreadyUploaded, done.VideoId);

        // Only a bare file name from the sheet, so an edited cell cannot point outside the episode folder.
        var path = Path.Combine(folder, Path.GetFileName(row.FileName));
        if (!File.Exists(path))
            return new UploadReport(row.Rank, row.FileName, UploadOutcome.FileMissing);

        if (dryRun)
            return new UploadReport(row.Rank, row.FileName, UploadOutcome.WouldUpload, Detail: BuildTitle(row));

        try
        {
            var id = await uploader.UploadPrivateAsync(path, BuildTitle(row), BuildDescription(row), row.Hashtags, cancellationToken);
            return new UploadReport(row.Rank, row.FileName, UploadOutcome.Uploaded, id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "YouTube upload failed for clip #{Rank}", row.Rank);
            return new UploadReport(row.Rank, row.FileName, UploadOutcome.Failed, Detail: ex.Message);
        }
    }

    /// <summary>YouTube: at most 100 characters and no angle brackets.</summary>
    internal static string BuildTitle(ApprovalRow row)
    {
        var title = Clean(row.Title);
        return title.Length <= 100 ? title : title[..99].TrimEnd() + "…";
    }

    internal static string BuildDescription(ApprovalRow row)
    {
        var tags = string.Join(' ', row.Hashtags.Select(t => "#" + t));
        var text = Clean(row.Caption) + (tags.Length > 0 ? "\n\n" + tags : "");
        return text.Length <= 5000 ? text : text[..5000];
    }

    private static string Clean(string s) => s.Replace("<", "").Replace(">", "").Trim();

    private sealed record UploadLogEntry(int Rank, string File, string VideoId, DateTimeOffset UploadedAt);
}
