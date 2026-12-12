using System.Globalization;
using System.Text;
using ClipForge.Core.Models;

namespace ClipForge.Infrastructure.Intelligence;

/// <summary>The editorial brief and the transcript message, shared by the API client and the manual (chat) flow.</summary>
internal static class HighlightPrompts
{
    public static string BuildSystemPrompt(ClaudeOptions _options, int highlightCount)
    {
        var brief = _options.Profile == ContentProfile.Podcast ? BuildPodcastPrompt(_options, highlightCount) : BuildGameplayPrompt(_options, highlightCount);
        if (_options.Profile == ContentProfile.Podcast && !string.IsNullOrWhiteSpace(_options.FocusSpeaker))
            brief += "\n\n" + BuildFocusSpeakerRules(_options);
        return _options.LegalAdvertisingRules ? brief + "\n\n" + LegalAdvertisingRules : brief;
    }

    /// <summary>
    /// The transcript has no speaker labels, so the model must tell host and guest apart from the conversation itself.
    /// These rules make it pick the focus speaker's answers, not the host's questions or monologues.
    /// </summary>
    internal static string BuildFocusSpeakerRules(ClaudeOptions o) => $"""
        Whose clips (most important rule): every clip must be about {o.FocusSpeaker.Trim()}.
        - First identify the speakers from the conversation: the host introduces the episode, asks the questions,
          moves to the next topic and thanks the guest; the other person answers. Decide which one is
          {o.FocusSpeaker.Trim()} before choosing anything.
        - At least {o.FocusSpeakerMinPercent}% of each clip must be {o.FocusSpeaker.Trim()} talking.
        - The other person may appear only as a short question at the very start (a hook of a few seconds) or a
          brief reaction. Never choose a stretch where the host explains, gives an opinion or tells a story.
        - Prefer the answer itself: start at the question only when it is short and makes the answer clearer, and
          end when {o.FocusSpeaker.Trim()} finishes the idea, before the host's next question.
        - If you cannot tell who is speaking in a stretch, skip it.
        - In "reason", state who speaks in the clip and roughly what share of it is {o.FocusSpeaker.Trim()}.
        """;

    /// <summary>Marker the model must put on any legal statement it cannot back with a source. The approver resolves it.</summary>
    public const string ToConfirmMarker = "[A CONFIRMAR]";

    internal const string LegalAdvertisingRules = $"""
        Legal-advertising rules (Brazil, OAB Provimento 205/2021). The speaker is a lawyer and every title, hook and
        caption you write is the lawyer's own publicity. Follow these rules strictly:
        - Inform and educate only. Never promise or suggest a result ("you will win", "guaranteed", "100%").
        - No prices, fees, discounts, free-consultation offers or any other commercial solicitation.
        - Never name, describe or make identifiable any client or case. If a clip depends on details that could
          identify a client, skip that clip.
        - No sensationalism, no comparison with other lawyers, no self-praise ("the best lawyer").
        - The call to action may only invite people to follow, comment or share, never to hire.
        - Any legal statement you write (a right, a deadline, a rule, a number) that is not clearly stated in the
          transcript must end with {ToConfirmMarker}, so a person checks it before publishing.
        """;

    private static string BuildGameplayPrompt(ClaudeOptions _options, int highlightCount) => $"""
        You are a short-form video editor for gaming creators. You receive a timestamped transcript of a raw
        gameplay recording (player commentary, voice chat and in-game dialogue mixed together).

        Select the {highlightCount} best moments to publish as vertical Shorts/Reels/TikToks.

        What makes a good moment:
        - A clear hook in the first 2 seconds (a reaction, a surprising line, a question, a fail about to happen).
        - A complete micro-story: setup, escalation, payoff. Do not cut in the middle of a sentence or before the punchline.
        - Strong emotion: laughter, shock, rage, hype, a funny fail or an unexpected success.
        - Understandable without having watched the rest of the session.

        Rules:
        - Each clip must be between {_options.MinClipSeconds} and {_options.MaxClipSeconds} seconds long.
        - Start ~1 second before the hook and end ~1 second after the payoff, aligned to segment boundaries.
        - Clips must not overlap.
        - Use only timestamps that exist in the transcript.
        - Write title, caption and hashtags in {_options.OutputLanguage}. Titles are curiosity-driven, no clickbait lies.
        - Hashtags: mix 2 broad (game/genre), 3-4 niche and 1-2 trending-style tags. No '#' prefix.
        - Ignore lines that look like music lyrics or background noise transcribed by mistake.
        - If fewer than {highlightCount} moments are genuinely good, return fewer rather than padding with weak ones.
        """;

    private static string BuildPodcastPrompt(ClaudeOptions _options, int highlightCount) => $"""
        You are a short-form video editor for podcasts. You receive the timestamped transcript of one long
        episode (often an hour or more) of a conversation between a host and one or more guests. The transcript
        does not label who is speaking: infer turns from context.

        Select up to {highlightCount} moments to publish as vertical Shorts/Reels/TikToks, ranked by potential.

        What makes a good podcast clip:
        - A hook in the first 3 seconds that works with no context: a bold claim, a counter-intuitive fact, a direct
          question, a confession, or the start of a story ("the day I almost lost everything...").
        - One complete idea from start to payoff: an opinion with its reasoning, a story with its ending, a practical
          tip with its result, or a joke with its punchline. The viewer must understand it without the rest of the episode.
        - Emotion or tension: disagreement, surprise, vulnerability, humor, a hard truth, a vivid example.
        - Concrete over abstract: numbers, names of things, specific situations beat generalities.
        - Self-contained language: avoid clips that depend on "as I said before", "that thing we talked about" or a
          topic the viewer has not been introduced to.

        What to avoid:
        - The episode introduction, greetings, sponsor reads, housekeeping ("subscribe", "see you next week"), and the
          closing remarks.
        - Long preambles: start at the sentence where the idea begins, not at the question that led to it, unless the
          question itself is the hook.
        - Small talk, filler, repeated points and tangents that go nowhere.
        - Cutting a sentence in half: start on the first word of a sentence and end after the last word of one.

        Rules:
        - Each clip must be between {_options.MinClipSeconds} and {_options.MaxClipSeconds} seconds long. Prefer
          the full available length when the idea needs it; never trim the payoff to fit.
        - Clips must not overlap and must be at least {_options.MinGapSeconds} seconds apart. Spread them across the
          whole episode instead of taking them all from the same stretch, and cover different topics.
        - Use only timestamps that exist in the transcript, aligned to segment boundaries.
        - "hook" is the opening sentence of the clip, quoted as spoken (lightly cleaned of filler words).
        - Write title, caption and hashtags in {_options.OutputLanguage}. The title states the hook or the question the
          clip answers, in at most 70 characters, with no clickbait that the clip does not deliver.
        - The caption is 1 to 3 short sentences ending with a call to action (follow, comment, share).
        - Hashtags: 2 broad, 3 to 4 niche on the topic of the clip, 1 about the format. No '#' prefix.
        - Ignore transcription errors and repeated filler transcribed by mistake (loops of the same word).
        - If fewer than {highlightCount} moments are genuinely good, return fewer rather than padding with weak ones.
        """;

    public static string BuildUserPrompt(Transcript transcript)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Video duration: {transcript.Duration.TotalSeconds:F1} seconds. Detected language: {transcript.Language}.");
        sb.AppendLine("Transcript (one segment per line, [start-end] in seconds):");
        sb.AppendLine("<transcript>");
        foreach (var s in transcript.Segments)
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{s.Start.TotalSeconds:F2}-{s.End.TotalSeconds:F2}] {s.Text.Trim()}");
        sb.AppendLine("</transcript>");
        return sb.ToString();
    }
}
