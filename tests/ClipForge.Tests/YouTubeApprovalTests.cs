using System.Text;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;
using ClipForge.Infrastructure.Publishing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClipForge.Tests;

public class YouTubeApprovalTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "clipforge-yt-" + Guid.NewGuid().ToString("N"));

    public YouTubeApprovalTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } }

    private sealed class FakeUploader : IYouTubeUploader
    {
        public List<(string File, string Title, string Description)> Calls { get; } = [];
        public Task<string> UploadPrivateAsync(string videoPath, string title, string description, IReadOnlyList<string> tags, CancellationToken cancellationToken)
        {
            Calls.Add((Path.GetFileName(videoPath), title, description));
            return Task.FromResult("vid" + Calls.Count);
        }
    }

    private static Highlight Clip(int rank, string title, string caption) => new()
    {
        Rank = rank, StartTime = TimeSpan.FromSeconds(rank * 100), EndTime = TimeSpan.FromSeconds(rank * 100 + 40),
        Title = title, Caption = caption, Hook = "Gancho", Hashtags = ["direito", "podcast"], Reason = "r", ViralityScore = 8
    };

    /// <summary>Writes the sheet the pipeline would write, then fills the decision column like the approver would.</summary>
    private void WriteSheet(params (Highlight H, string Decision)[] clips)
    {
        var items = clips.Select(c => new ClipManifestItem(c.H, $"{c.H.Rank:00}_corte.mp4", 1)).ToList();
        var lines = ClipManifest.BuildApprovalCsv(items).TrimEnd().Split(Environment.NewLine).ToList();
        for (var i = 0; i < clips.Length; i++)
            lines[i + 1] = lines[i + 1][..^1] + clips[i].Decision + ";"; // row ends in ";decisao;observacao", both empty
        File.WriteAllText(Path.Combine(_dir, ClipManifest.ApprovalFileName), string.Join("\r\n", lines), new UTF8Encoding(true));
        foreach (var item in items) File.WriteAllBytes(Path.Combine(_dir, item.FileName), [1, 2, 3]);
    }

    private ApprovedClipPublisher Sut(FakeUploader uploader, bool enabled = true) =>
        new(uploader, Options.Create(new YouTubeOptions { Enabled = enabled }), NullLogger<ApprovedClipPublisher>.Instance);

    [Fact]
    public async Task Only_clips_marked_ok_are_uploaded()
    {
        WriteSheet((Clip(1, "Um", "Legenda um."), "ok"), (Clip(2, "Dois", "Legenda dois."), "ajustar"), (Clip(3, "Tres", "Legenda tres."), ""), (Clip(4, "Quatro", "L."), " OK "));
        var uploader = new FakeUploader();

        var reports = await Sut(uploader).PublishApprovedAsync(_dir, CancellationToken.None);

        Assert.Equal(["01_corte.mp4", "04_corte.mp4"], uploader.Calls.Select(c => c.File));
        Assert.Equal([UploadOutcome.Uploaded, UploadOutcome.NotApproved, UploadOutcome.NotApproved, UploadOutcome.Uploaded], reports.Select(r => r.Outcome));
        Assert.Equal("Legenda um.\n\n#direito #podcast", uploader.Calls[0].Description);
    }

    [Fact]
    public async Task Disabled_by_default_sends_nothing()
    {
        WriteSheet((Clip(1, "Um", "L."), "ok"));
        var uploader = new FakeUploader();

        await Assert.ThrowsAsync<PipelineException>(() => Sut(uploader, enabled: false).PublishApprovedAsync(_dir, CancellationToken.None));
        Assert.Empty(uploader.Calls);
        Assert.False(new YouTubeOptions().Enabled);
    }

    [Fact]
    public async Task A_pending_claim_blocks_the_upload_even_when_marked_ok()
    {
        WriteSheet((Clip(1, "Um", "O prazo é de 5 anos [A CONFIRMAR]."), "ok"));
        var uploader = new FakeUploader();

        var reports = await Sut(uploader).PublishApprovedAsync(_dir, CancellationToken.None);

        Assert.Empty(uploader.Calls);
        Assert.Equal(UploadOutcome.PendingClaim, reports.Single().Outcome);
    }

    [Fact]
    public async Task A_second_run_does_not_upload_the_same_clip_twice()
    {
        WriteSheet((Clip(1, "Um", "L."), "ok"));
        var uploader = new FakeUploader();

        await Sut(uploader).PublishApprovedAsync(_dir, CancellationToken.None);
        var second = await Sut(uploader).PublishApprovedAsync(_dir, CancellationToken.None);

        Assert.Single(uploader.Calls);
        Assert.Equal(UploadOutcome.AlreadyUploaded, second.Single().Outcome);
        Assert.Equal("vid1", second.Single().VideoId);
    }

    [Fact]
    public void Sheet_saved_by_excel_as_ansi_with_commas_and_edited_title_is_read()
    {
        const string csv = "corte,arquivo,inicio,fim,titulo,frase_gancho,legenda,hashtags,a_confirmar,decisao (ok/ajustar),observacao\r\n" +
                           "1,01_a.mp4,00:01:00,00:01:40,\"Título, editado\",Gancho,\"Legenda\r\ncom quebra\",#direito #oab,,ok,\r\n\r\n";
        var bytes = Encoding.Latin1.GetBytes(csv); // close enough to Windows-1252 for these accents

        var rows = ApprovalSheet.Parse(ApprovalSheet.Decode(bytes));

        var row = Assert.Single(rows);
        Assert.Equal("Título, editado", row.Title);
        Assert.Equal("Legenda\ncom quebra", row.Caption);
        Assert.Equal(["direito", "oab"], row.Hashtags);
        Assert.True(row.IsApproved);
    }

    [Fact]
    public void Title_is_cut_to_100_characters_and_angle_brackets_are_removed()
    {
        var row = new ApprovalRow(1, "f.mp4", "<b>" + new string('a', 120), "", "c", [], "ok");

        var title = ApprovedClipPublisher.BuildTitle(row);

        Assert.Equal(100, title.Length);
        Assert.DoesNotContain("<", title);
    }

    [Fact]
    public async Task Dry_run_lists_what_would_go_and_sends_nothing_even_when_disabled()
    {
        WriteSheet((Clip(1, "Um", "L."), "ok"), (Clip(2, "Dois", "L."), "ajustar"));
        var uploader = new FakeUploader();

        var reports = await Sut(uploader, enabled: false).PublishApprovedAsync(_dir, CancellationToken.None, dryRun: true);

        Assert.Empty(uploader.Calls);
        Assert.Equal([UploadOutcome.WouldUpload, UploadOutcome.NotApproved], reports.Select(r => r.Outcome));
        Assert.False(File.Exists(Path.Combine(_dir, ApprovedClipPublisher.LogFileName)));
    }

    [Fact]
    public void The_uploader_can_only_send_private_videos()
    {
        Assert.Equal("private", GoogleYouTubeUploader.Privacy);
    }
}
