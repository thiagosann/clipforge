using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using ClipForge.Infrastructure.Intelligence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClipForge.Tests;

public class ClaudeCliFlowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "clipforge-cli-" + Guid.NewGuid().ToString("N"));

    public ClaudeCliFlowTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    private static readonly Transcript Episode = new("pt", TimeSpan.FromMinutes(60),
    [
        new TranscriptSegment(0, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(8), "O maior erro de quem abre um negócio é gastar antes de vender.")
    ]);

    private static ClaudeCliHighlightAnalyzer CreateSut(string executable) => new(
        Options.Create(new ClaudeOptions { Profile = ContentProfile.Podcast, MinClipSeconds = 25, MaxClipSeconds = 60, MinGapSeconds = 45, CliExecutable = executable, CliTimeoutMinutes = 1 }),
        NullLogger<ClaudeCliHighlightAnalyzer>.Instance);

    [Fact]
    public async Task Existing_highlights_file_is_used_without_calling_the_cli()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "highlights.json"), """
            ```json
            {"highlights":[{"start_seconds":100,"end_seconds":150,"title":"A","caption":"c","hashtags":["x"],"reason":"r","virality_score":9}]}
            ```
            """);

        // The executable does not exist: if the analyzer tried to run it, this would throw.
        var result = await CreateSut("claude-que-nao-existe").AnalyzeAsync(Episode, 8, _dir, CancellationToken.None);

        Assert.Single(result.Highlights);
    }

    [Fact]
    public async Task Missing_cli_gives_an_actionable_error_and_leaves_no_highlights_file()
    {
        var ex = await Assert.ThrowsAsync<PipelineException>(() =>
            CreateSut("claude-que-nao-existe").AnalyzeAsync(Episode, 8, _dir, CancellationToken.None));

        Assert.Contains("Claude Code", ex.Message);
        Assert.False(File.Exists(Path.Combine(_dir, "highlights.json")));
        Assert.True(File.Exists(Path.Combine(_dir, "PROMPT-PARA-CLAUDE.md"))); // still usable for the manual fallback
    }
}
