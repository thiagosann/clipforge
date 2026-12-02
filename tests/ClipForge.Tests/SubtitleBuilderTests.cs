using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;

namespace ClipForge.Tests;

public class SubtitleBuilderTests
{
    private readonly SubtitleBuilder _sut = new(maxWordsPerCue: 3);

    private static Transcript MakeTranscript(params (double start, double end, string text)[] segments)
    {
        var list = segments.Select((s, i) =>
            new TranscriptSegment(i, TimeSpan.FromSeconds(s.start), TimeSpan.FromSeconds(s.end), s.text)).ToList();
        var duration = list.Count > 0 ? list.Max(s => s.End) : TimeSpan.Zero;
        return new Transcript("pt", duration, list);
    }

    [Fact]
    public void Returns_empty_when_no_segments_overlap()
    {
        var transcript = MakeTranscript((10, 15, "fora do intervalo"));
        var cues = _sut.BuildCues(transcript, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(5));
        Assert.Empty(cues);
    }

    [Fact]
    public void Single_short_segment_becomes_single_cue()
    {
        var transcript = MakeTranscript((2, 4, "boa jogada"));
        var cues = _sut.BuildCues(transcript, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(10));

        Assert.Single(cues);
        Assert.Equal("boa jogada", cues[0].Text);
        Assert.Equal(TimeSpan.FromSeconds(2), cues[0].Start);
    }

    [Fact]
    public void Long_segment_splits_into_chunks_of_max_words()
    {
        var transcript = MakeTranscript((0, 6, "um dois tres quatro cinco seis"));
        var cues = _sut.BuildCues(transcript, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(6));

        Assert.Equal(2, cues.Count);
        Assert.Equal("um dois tres", cues[0].Text);
        Assert.Equal("quatro cinco seis", cues[1].Text);
    }

    [Fact]
    public void Cues_are_rebased_to_clip_relative_time()
    {
        var transcript = MakeTranscript((10, 12, "momento épico"));
        var cues = _sut.BuildCues(transcript, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20));

        Assert.Single(cues);
        Assert.Equal(TimeSpan.Zero, cues[0].Start);
        Assert.Equal(TimeSpan.FromSeconds(2), cues[0].End);
    }

    [Fact]
    public void Partially_overlapping_segment_is_clipped()
    {
        var transcript = MakeTranscript((8, 12, "parte dentro parte fora"));
        var cues = _sut.BuildCues(transcript, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20));

        Assert.True(cues.Count > 0);
        Assert.True(cues[0].Start >= TimeSpan.Zero, "Cue start should be >= 0 (clip-relative)");
    }

    [Fact]
    public void Empty_text_segments_are_skipped()
    {
        var transcript = MakeTranscript((0, 2, "   "), (2, 4, "válido"));
        var cues = _sut.BuildCues(transcript, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(5));

        Assert.Single(cues);
        Assert.Equal("válido", cues[0].Text);
    }

    [Fact]
    public void Multiple_segments_produce_sequential_cues()
    {
        var transcript = MakeTranscript((0, 3, "primeiro"), (3, 6, "segundo"), (6, 9, "terceiro"));
        var cues = _sut.BuildCues(transcript, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(9));

        Assert.Equal(3, cues.Count);
        for (int i = 1; i < cues.Count; i++)
            Assert.True(cues[i].Start >= cues[i - 1].End || cues[i].Start >= cues[i - 1].Start,
                "Cues should be in chronological order");
    }

    [Fact]
    public void Custom_max_words_per_cue()
    {
        var builder = new SubtitleBuilder(maxWordsPerCue: 2);
        var transcript = MakeTranscript((0, 4, "um dois tres quatro"));
        var cues = builder.BuildCues(transcript, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(4));

        Assert.Equal(2, cues.Count);
        Assert.Equal("um dois", cues[0].Text);
        Assert.Equal("tres quatro", cues[1].Text);
    }
}
