using System.Text.Json;
using ClipForge.Core.Models;
using ClipForge.Infrastructure.Intelligence;

namespace ClipForge.Tests;

public class FocusSpeakerTests
{
    [Fact]
    public void Podcast_brief_centers_the_clips_on_the_focus_speaker()
    {
        var prompt = HighlightPrompts.BuildSystemPrompt(new ClaudeOptions
        {
            Profile = ContentProfile.Podcast,
            FocusSpeaker = "the lawyer who answers the questions",
            FocusSpeakerMinPercent = 80
        }, 8);

        Assert.Contains("every clip must be about the lawyer who answers the questions", prompt);
        Assert.Contains("At least 80% of each clip must be the lawyer who answers the questions talking", prompt);
        Assert.Contains("Never choose a stretch where the host explains", prompt);
        Assert.Contains("state who speaks in the clip", prompt);
    }

    [Fact]
    public void Without_a_focus_speaker_or_outside_podcasts_the_rule_is_absent()
    {
        var none = HighlightPrompts.BuildSystemPrompt(new ClaudeOptions { Profile = ContentProfile.Podcast }, 8);
        var gameplay = HighlightPrompts.BuildSystemPrompt(new ClaudeOptions { Profile = ContentProfile.Gameplay, FocusSpeaker = "x" }, 3);

        Assert.DoesNotContain("Whose clips", none);
        Assert.DoesNotContain("Whose clips", gameplay);
    }

    [Theory]
    [InlineData("appsettings.podcast.json")]
    [InlineData("appsettings.oab.json")]
    public void Profiles_describe_a_role_and_no_name(string file)
    {
        var path = Path.Combine(FindRepoRoot(), "src", "ClipForge.Worker", file);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));

        var focus = doc.RootElement.GetProperty("Claude").GetProperty("FocusSpeaker").GetString()!;

        Assert.Contains("answers the questions", focus);
        Assert.DoesNotMatch(@"\b[A-Z][a-z]+ [A-Z][a-z]+\b", focus); // no "First Last" person names in a public repo
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ClipForge.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("ClipForge.sln not found");
    }
}
