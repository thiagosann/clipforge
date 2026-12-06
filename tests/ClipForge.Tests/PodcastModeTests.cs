using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;
using ClipForge.Infrastructure.Intelligence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClipForge.Tests;

public class PodcastModeTests
{
    private static ClaudeHighlightAnalyzer CreateSut(ClaudeOptions options) =>
        new(new HttpClient(), Options.Create(options), NullLogger<ClaudeHighlightAnalyzer>.Instance);

    private static HighlightDto H(double start, double end, int score = 8, string title = "T") =>
        new(start, end, title, "caption", ["tag1", "tag2"], "reason", score);

    private static readonly TimeSpan OneHour = TimeSpan.FromHours(1);

    // ---- MinGapSeconds ----

    [Fact]
    public void Clips_closer_than_the_minimum_gap_are_rejected_and_the_best_one_wins()
    {
        var sut = CreateSut(new ClaudeOptions { MinClipSeconds = 25, MaxClipSeconds = 60, MinGapSeconds = 45 });
        // B (score 9) ends at 100; A (score 7) starts at 120: only 20 s apart, so A is dropped.
        var dto = new HighlightResponseDto([H(40, 100, score: 9, title: "B"), H(120, 170, score: 7, title: "A")]);

        var result = sut.Validate(dto, OneHour, 8);

        Assert.Single(result);
        Assert.Equal("B", result[0].Title);
    }

    [Fact]
    public void Clips_exactly_at_the_minimum_gap_are_kept()
    {
        var sut = CreateSut(new ClaudeOptions { MinClipSeconds = 25, MaxClipSeconds = 60, MinGapSeconds = 45 });
        var dto = new HighlightResponseDto([H(40, 100, score: 9), H(145, 200, score: 7)]);

        var result = sut.Validate(dto, OneHour, 8);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Gap_also_applies_when_the_weaker_clip_comes_first_in_the_video()
    {
        var sut = CreateSut(new ClaudeOptions { MinClipSeconds = 25, MaxClipSeconds = 60, MinGapSeconds = 45 });
        var dto = new HighlightResponseDto([H(100, 160, score: 5, title: "weak"), H(190, 250, score: 9, title: "strong")]);

        var result = sut.Validate(dto, OneHour, 8);

        Assert.Single(result);
        Assert.Equal("strong", result[0].Title);
    }

    [Fact]
    public void Default_gap_of_zero_keeps_the_old_behaviour_for_adjacent_clips()
    {
        var sut = CreateSut(new ClaudeOptions { MinClipSeconds = 15, MaxClipSeconds = 60 });
        var dto = new HighlightResponseDto([H(0, 30, score: 9), H(30, 60, score: 8)]);

        var result = sut.Validate(dto, OneHour, 8);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Podcast_returns_up_to_the_requested_count_spread_over_the_episode()
    {
        var sut = CreateSut(new ClaudeOptions { MinClipSeconds = 25, MaxClipSeconds = 60, MinGapSeconds = 45 });
        var dto = new HighlightResponseDto(Enumerable.Range(0, 12).Select(i => H(i * 300, i * 300 + 50, score: 10 - i % 5)).ToList());

        var result = sut.Validate(dto, OneHour, 8);

        Assert.Equal(8, result.Count);
        Assert.Equal(Enumerable.Range(1, 8), result.Select(r => r.Rank));
    }

    // ---- Prompt per profile ----

    [Fact]
    public void Podcast_profile_uses_the_podcast_brief_with_the_configured_limits()
    {
        var sut = CreateSut(new ClaudeOptions { Profile = ContentProfile.Podcast, MinClipSeconds = 25, MaxClipSeconds = 60, MinGapSeconds = 45, OutputLanguage = "pt-BR" });

        var prompt = sut.BuildSystemPrompt(8);

        Assert.Contains("podcast", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("up to 8 moments", prompt);
        Assert.Contains("between 25 and 60 seconds", prompt);
        Assert.Contains("at least 45 seconds apart", prompt);
        Assert.Contains("pt-BR", prompt);
        Assert.Contains("sponsor", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Gameplay_profile_keeps_the_gaming_brief()
    {
        var sut = CreateSut(new ClaudeOptions { Profile = ContentProfile.Gameplay });

        var prompt = sut.BuildSystemPrompt(3);

        Assert.Contains("gaming creators", prompt);
        Assert.DoesNotContain("podcast", prompt, StringComparison.OrdinalIgnoreCase);
    }

    // ---- ClipManifest ----

    private static Highlight Clip(int rank, string title) => new()
    {
        Rank = rank,
        StartTime = TimeSpan.FromSeconds(125),
        EndTime = TimeSpan.FromSeconds(180),
        Title = title,
        Caption = "Legenda de teste. Siga para mais.",
        Hashtags = ["podcast", "negocios"],
        Reason = "Gancho forte",
        ViralityScore = 9
    };

    [Fact]
    public async Task Manifest_writes_the_publishing_sheet_json_and_transcript()
    {
        var dir = Path.Combine(Path.GetTempPath(), "clipforge-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var transcript = new Transcript("pt", TimeSpan.FromMinutes(62),
                [new TranscriptSegment(0, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), "Olá, pessoal")]);
            var items = new[] { new ClipManifestItem(Clip(1, "O erro que custou caro"), "01_o-erro.mp4", 5 * 1024 * 1024) };

            await ClipManifest.WriteAsync(dir, "episodio.mp4", transcript, "claude-sonnet-5-5", items, CancellationToken.None);

            var md = await File.ReadAllTextAsync(Path.Combine(dir, "PUBLICAR.md"));
            Assert.Contains("## 1. O erro que custou caro", md);
            Assert.Contains("`01_o-erro.mp4`", md);
            Assert.Contains("00:02:05 a 00:03:00", md);
            Assert.Contains("#podcast #negocios", md);
            Assert.Contains("1 cortes de um vídeo de 01:02:00", md);

            var json = await File.ReadAllTextAsync(Path.Combine(dir, "clips.json"));
            Assert.Contains("\"file\": \"01_o-erro.mp4\"", json);
            Assert.Contains("\"viralityScore\": 9", json);

            var txt = await File.ReadAllTextAsync(Path.Combine(dir, "transcricao.txt"));
            Assert.Contains("[00:00:01 - 00:00:04] Olá, pessoal", txt);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
