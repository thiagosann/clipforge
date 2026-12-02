using ClipForge.Infrastructure.Intelligence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClipForge.Tests;

public class ClaudeHighlightAnalyzerValidateTests
{
    private static ClaudeHighlightAnalyzer CreateSut(int minClip = 15, int maxClip = 60) =>
        new(
            new HttpClient(),
            Options.Create(new ClaudeOptions { MinClipSeconds = minClip, MaxClipSeconds = maxClip }),
            NullLogger<ClaudeHighlightAnalyzer>.Instance);

    private static HighlightDto H(double start, double end, int score = 8, string title = "Test") =>
        new(start, end, title, "caption", ["tag1", "tag2"], "reason", score);

    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    [Fact]
    public void Valid_highlight_is_accepted()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(10, 30)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Single(result);
        Assert.Equal(TimeSpan.FromSeconds(10), result[0].StartTime);
        Assert.Equal(TimeSpan.FromSeconds(30), result[0].EndTime);
    }

    [Fact]
    public void Highlights_are_ranked_by_virality_score_descending()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(0, 20, score: 5), H(60, 80, score: 9), H(120, 140, score: 7)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Equal(3, result.Count);
        Assert.Equal(1, result[0].Rank);
        Assert.Equal(TimeSpan.FromSeconds(60), result[0].StartTime);
    }

    [Fact]
    public void Clip_shorter_than_min_is_padded()
    {
        var sut = CreateSut(minClip: 15);
        var dto = new HighlightResponseDto([H(50, 55)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Single(result);
        Assert.True((result[0].EndTime - result[0].StartTime).TotalSeconds >= 15,
            "Clip should be padded to at least minimum duration");
    }

    [Fact]
    public void Clip_longer_than_max_is_truncated()
    {
        var sut = CreateSut(maxClip: 60);
        var dto = new HighlightResponseDto([H(10, 100)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Single(result);
        Assert.True((result[0].EndTime - result[0].StartTime).TotalSeconds <= 60,
            "Clip should be truncated to max duration");
    }

    [Fact]
    public void Clips_clamped_to_source_duration()
    {
        var sut = CreateSut();
        var shortVideo = TimeSpan.FromSeconds(40);
        var dto = new HighlightResponseDto([H(20, 50)]);

        var result = sut.Validate(dto, shortVideo, 3);

        Assert.Single(result);
        Assert.True(result[0].EndTime <= shortVideo, "End time should not exceed source duration");
        Assert.True(result[0].StartTime >= TimeSpan.Zero, "Start time should not be negative");
    }

    [Fact]
    public void Overlapping_highlights_are_discarded()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(10, 30, score: 9), H(20, 40, score: 8)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Single(result);
        Assert.Equal(TimeSpan.FromSeconds(10), result[0].StartTime);
    }

    [Fact]
    public void Invalid_range_is_discarded()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(30, 10), H(60, 80)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Single(result);
        Assert.Equal(TimeSpan.FromSeconds(60), result[0].StartTime);
    }

    [Fact]
    public void NaN_and_infinity_are_discarded()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(double.NaN, 20), H(10, double.PositiveInfinity), H(60, 80)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Single(result);
        Assert.Equal(TimeSpan.FromSeconds(60), result[0].StartTime);
    }

    [Fact]
    public void Score_is_clamped_to_1_through_10()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(10, 30, score: 15), H(60, 80, score: -3)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.All(result, h =>
        {
            Assert.InRange(h.ViralityScore, 1, 10);
        });
    }

    [Fact]
    public void Count_limits_output()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(0, 20), H(30, 50), H(60, 80), H(90, 110)]);

        var result = sut.Validate(dto, FiveMinutes, 2);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Hashtags_are_cleaned()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([new HighlightDto(10, 30, "Test", "cap",
            ["#gta6", " gaming ", "gta6", "  ", "tag with space"], "reason", 8)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Single(result);
        Assert.DoesNotContain(result[0].Hashtags, h => h.StartsWith('#'));
        Assert.DoesNotContain(result[0].Hashtags, h => h.Contains(' '));
        Assert.DoesNotContain(result[0].Hashtags, h => h.Length == 0);
        Assert.Equal(result[0].Hashtags.Count, result[0].Hashtags.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Clip_too_short_for_min_near_video_end_is_discarded()
    {
        var sut = CreateSut(minClip: 15);
        var shortVideo = TimeSpan.FromSeconds(10);
        var dto = new HighlightResponseDto([H(5, 8)]);

        var result = sut.Validate(dto, shortVideo, 3);

        Assert.Empty(result);
    }

    [Fact]
    public void Ranks_are_sequential_starting_at_1()
    {
        var sut = CreateSut();
        var dto = new HighlightResponseDto([H(0, 20, score: 9), H(30, 50, score: 7), H(60, 80, score: 5)]);

        var result = sut.Validate(dto, FiveMinutes, 3);

        Assert.Equal(3, result.Count);
        Assert.Equal(1, result[0].Rank);
        Assert.Equal(2, result[1].Rank);
        Assert.Equal(3, result[2].Rank);
    }
}
