using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;
using ClipForge.Infrastructure.Intelligence;

namespace ClipForge.Tests;

public class ApprovalFlowTests
{
    private static Highlight Clip(int rank, string title, string caption, string hook = "Você sabia que isso muda tudo?") => new()
    {
        Rank = rank,
        StartTime = TimeSpan.FromSeconds(125),
        EndTime = TimeSpan.FromSeconds(180),
        Title = title,
        Caption = caption,
        Hook = hook,
        Hashtags = ["direito", "podcast"],
        Reason = "Gancho forte",
        ViralityScore = 9
    };

    [Fact]
    public void Approval_csv_has_one_row_per_clip_with_empty_decision_columns()
    {
        var items = new[]
        {
            new ClipManifestItem(Clip(1, "Prazo que quase ninguém conhece", "O prazo é de 5 anos [A CONFIRMAR]. Siga para mais."), "01_prazo.mp4", 1),
            new ClipManifestItem(Clip(2, "Título; com \"aspas\"", "Legenda\ncom quebra."), "02_titulo.mp4", 1)
        };

        var lines = ClipManifest.BuildApprovalCsv(items).TrimEnd().Split(Environment.NewLine);

        Assert.Equal(3, lines.Length);
        Assert.StartsWith("corte;arquivo;inicio;fim;titulo;frase_gancho;legenda;hashtags;a_confirmar;decisao", lines[0]);
        Assert.Equal("1;01_prazo.mp4;00:02:05;00:03:00;Prazo que quase ninguém conhece;Você sabia que isso muda tudo?;O prazo é de 5 anos [A CONFIRMAR]. Siga para mais.;#direito #podcast;sim;;", lines[1]);
        Assert.Equal("2;02_titulo.mp4;00:02:05;00:03:00;\"Título; com \"\"aspas\"\"\";Você sabia que isso muda tudo?;Legenda com quebra.;#direito #podcast;;;", lines[2]);
    }

    [Fact]
    public async Task Manifest_writes_approval_csv_and_flags_pending_claims_in_publicar()
    {
        var dir = Path.Combine(Path.GetTempPath(), "clipforge-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var transcript = new Transcript("pt", TimeSpan.FromMinutes(60),
                [new TranscriptSegment(0, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), "Olá")]);
            var items = new[] { new ClipManifestItem(Clip(1, "Prazo", "São 5 anos [A CONFIRMAR]."), "01_prazo.mp4", 1) };

            await ClipManifest.WriteAsync(dir, "episodio.mp4", transcript, "claude-sonnet-5-5", items, CancellationToken.None);

            var csvBytes = await File.ReadAllBytesAsync(Path.Combine(dir, ClipManifest.ApprovalFileName));
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csvBytes[..3]); // BOM: Excel opens accents correctly

            var md = await File.ReadAllTextAsync(Path.Combine(dir, "PUBLICAR.md"));
            Assert.Contains("Nada é postado sozinho", md);
            Assert.Contains("1 corte(s) têm afirmação marcada [A CONFIRMAR]", md);
            Assert.Contains("**Frase-gancho:** \"Você sabia que isso muda tudo?\"", md);

            var json = await File.ReadAllTextAsync(Path.Combine(dir, "clips.json"));
            Assert.Contains("\"hook\":", json);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Oab_rules_are_added_to_the_brief_only_when_enabled()
    {
        var off = HighlightPrompts.BuildSystemPrompt(new ClaudeOptions { Profile = ContentProfile.Podcast }, 8);
        var on = HighlightPrompts.BuildSystemPrompt(new ClaudeOptions { Profile = ContentProfile.Podcast, LegalAdvertisingRules = true }, 8);

        Assert.DoesNotContain("Provimento 205/2021", off);
        Assert.Contains("Provimento 205/2021", on);
        Assert.Contains("[A CONFIRMAR]", on);
        Assert.Contains("Never promise or suggest a result", on);
        Assert.Contains("No prices", on);
        Assert.Contains("Never name, describe or make identifiable any client", on);
    }

    [Fact]
    public void Hook_survives_validation_and_is_optional_in_manual_answers()
    {
        var validator = new HighlightValidator(new ClaudeOptions { MinClipSeconds = 25, MaxClipSeconds = 60 },
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var dto = new HighlightResponseDto(
        [
            new HighlightDto(10, 50, "Com gancho", "c", ["t"], "r", 9, "  Ninguém te conta isso.  "),
            new HighlightDto(200, 240, "Sem gancho", "c", ["t"], "r", 8)
        ]);

        var result = validator.Validate(dto, TimeSpan.FromHours(1), 8);

        Assert.Equal("Ninguém te conta isso.", result[0].Hook);
        Assert.Equal("", result[1].Hook);

        var parsed = ManualHighlightAnalyzer.Parse("""{"highlights":[{"start_seconds":1,"end_seconds":40,"title":"t","caption":"c","hashtags":["a"],"reason":"r","virality_score":5}]}""");
        Assert.Null(parsed.Highlights[0].Hook);
    }

    [Fact]
    public void Api_schema_requires_the_hook()
    {
        var required = HighlightSchema.Json.GetProperty("properties").GetProperty("highlights")
            .GetProperty("items").GetProperty("required").EnumerateArray().Select(e => e.GetString());

        Assert.Contains("hook", required);
    }
}
