using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;
using ClipForge.Infrastructure.Intelligence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClipForge.Tests;

public class ManualFlowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "clipforge-manual-" + Guid.NewGuid().ToString("N"));

    public ManualFlowTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    private static readonly Transcript Episode = new("pt", TimeSpan.FromMinutes(60),
    [
        new TranscriptSegment(0, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(8), "O maior erro de quem abre um negócio é gastar antes de vender."),
        new TranscriptSegment(1, TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(20), "Eu perdi trinta mil reais em seis meses por causa disso.")
    ]);

    private static ManualHighlightAnalyzer CreateSut() => new(
        Options.Create(new ClaudeOptions { Profile = ContentProfile.Podcast, MinClipSeconds = 25, MaxClipSeconds = 60, MinGapSeconds = 45 }),
        NullLogger<ManualHighlightAnalyzer>.Instance);

    private const string ValidJson = """
        {"highlights":[
          {"start_seconds":100,"end_seconds":150,"title":"A","caption":"c","hashtags":["x"],"reason":"r","virality_score":9},
          {"start_seconds":1000,"end_seconds":1050,"title":"B","caption":"c","hashtags":["#y z"],"reason":"r","virality_score":7}
        ]}
        """;

    [Fact]
    public async Task Without_highlights_file_it_writes_the_prompt_and_pauses()
    {
        var ex = await Assert.ThrowsAsync<AwaitingHighlightsException>(() =>
            CreateSut().AnalyzeAsync(Episode, 8, _dir, CancellationToken.None));

        var prompt = await File.ReadAllTextAsync(Path.Combine(_dir, ManualHighlightAnalyzer.PromptFileName));
        Assert.Contains("highlights.json", ex.Message);
        Assert.Contains("<instructions>", prompt);
        Assert.Contains("podcast", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"start_seconds\"", prompt);                     // answer format
        Assert.Contains("O maior erro de quem abre um negócio", prompt);  // the transcript itself
        Assert.Contains("[0.00-8.00]", prompt);                           // with timestamps
    }

    [Fact]
    public async Task With_highlights_file_it_validates_and_returns_the_clips()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, ManualHighlightAnalyzer.HighlightsFileName), ValidJson);

        var result = await CreateSut().AnalyzeAsync(Episode, 8, _dir, CancellationToken.None);

        Assert.Equal(2, result.Highlights.Count);
        Assert.Equal("A", result.Highlights[0].Title);                    // ranked by score
        Assert.Single(result.Highlights[1].Hashtags);                     // "#y z" cleaned to "yz"
        Assert.Equal("yz", result.Highlights[1].Hashtags[0]);
    }

    [Fact]
    public void Parse_accepts_a_json_fence_with_chatter_around_it()
    {
        var raw = "Claro! Aqui estão os cortes:\n```json\n" + ValidJson + "\n```\nQuer ajustar algo?";

        var dto = ManualHighlightAnalyzer.Parse(raw);

        Assert.Equal(2, dto.Highlights.Count);
    }

    [Theory]
    [InlineData("não é json")]
    [InlineData("{ \"highlights\": [ { \"start_seconds\": 1 } ] ")]
    [InlineData("{ \"outra\": 1 }")]
    public void Parse_rejects_text_that_is_not_the_highlight_json(string raw)
    {
        Assert.Throws<PipelineException>(() => ManualHighlightAnalyzer.Parse(raw));
    }

    [Fact]
    public void Parse_rejects_highlights_missing_required_fields()
    {
        var raw = """{"highlights":[{"start_seconds":10,"end_seconds":50,"virality_score":5}]}""";

        Assert.Throws<PipelineException>(() => ManualHighlightAnalyzer.Parse(raw));
    }

    [Fact]
    public async Task Clips_that_break_the_rules_are_reported_not_silently_accepted()
    {
        // Two clips 10 s apart with a 45 s minimum gap: only the best survives; none usable would throw.
        var json = """
            {"highlights":[
              {"start_seconds":100,"end_seconds":150,"title":"A","caption":"c","hashtags":["x"],"reason":"r","virality_score":9},
              {"start_seconds":160,"end_seconds":210,"title":"B","caption":"c","hashtags":["x"],"reason":"r","virality_score":8}]}
            """;
        await File.WriteAllTextAsync(Path.Combine(_dir, ManualHighlightAnalyzer.HighlightsFileName), json);

        var result = await CreateSut().AnalyzeAsync(Episode, 8, _dir, CancellationToken.None);

        Assert.Single(result.Highlights);
    }

    // ---- TranscriptStore ----

    [Fact]
    public async Task Transcript_cache_round_trips()
    {
        var source = Path.Combine(_dir, "ep.mp4");
        await File.WriteAllTextAsync(source, "x");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(-5));

        await TranscriptStore.SaveAsync(_dir, Episode, CancellationToken.None);
        var loaded = await TranscriptStore.TryLoadAsync(_dir, source, CancellationToken.None);

        Assert.NotNull(loaded);
        Assert.Equal(Episode.Segments.Count, loaded!.Segments.Count);
        Assert.Equal(Episode.Duration, loaded.Duration);
        Assert.Equal(Episode.Segments[1].Text, loaded.Segments[1].Text);
    }

    [Fact]
    public async Task Transcript_cache_is_ignored_when_the_video_is_newer()
    {
        var source = Path.Combine(_dir, "ep.mp4");
        await TranscriptStore.SaveAsync(_dir, Episode, CancellationToken.None);
        await File.WriteAllTextAsync(source, "novo");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(5));

        Assert.Null(await TranscriptStore.TryLoadAsync(_dir, source, CancellationToken.None));
    }

    [Fact]
    public async Task Corrupted_transcript_cache_falls_back_to_transcribing_again()
    {
        var source = Path.Combine(_dir, "ep.mp4");
        await File.WriteAllTextAsync(source, "x");
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(-5));
        await File.WriteAllTextAsync(Path.Combine(_dir, TranscriptStore.FileName), "{ quebrado");

        Assert.Null(await TranscriptStore.TryLoadAsync(_dir, source, CancellationToken.None));
    }
}
