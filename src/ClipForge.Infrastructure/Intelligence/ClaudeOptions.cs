using System.ComponentModel.DataAnnotations;
using ClipForge.Core.Models;

namespace ClipForge.Infrastructure.Intelligence;

public sealed class ClaudeOptions
{
    public const string SectionName = "Claude";

    /// <summary>The end user's own key (BYOK). Never ship your key inside the app.</summary>
    [Required(AllowEmptyStrings = false)]
    public string ApiKey { get; set; } = "";

    public string BaseUrl { get; set; } = "https://api.anthropic.com/";

    /// <summary>Sonnet is the cost/quality sweet spot for this task; Haiku for cheaper bulk runs, Opus for harder edits.</summary>
    public string Model { get; set; } = "claude-sonnet-5-5";

    [Range(1024, 64000)]
    public int MaxTokens { get; set; } = 8000;

    /// <summary>Content language for titles, captions and hashtags (e.g. "pt-BR", "en-US").</summary>
    public string OutputLanguage { get; set; } = "pt-BR";

    [Range(5, 180)]
    public int MinClipSeconds { get; set; } = 15;

    [Range(5, 180)]
    public int MaxClipSeconds { get; set; } = 60;

    /// <summary>Which kind of recording is being cut. Selects the editorial brief sent to the model.</summary>
    public ContentProfile Profile { get; set; } = ContentProfile.Gameplay;

    /// <summary>Minimum silence, in seconds, between two chosen clips. 0 = clips only may not overlap. Podcasts use ~45 so the clips do not all come from the same stretch.</summary>
    [Range(0, 600)]
    public int MinGapSeconds { get; set; }

    /// <summary>
    /// Brazilian legal-advertising rules (OAB, Provimento 205/2021) for titles, captions and hooks: inform, never
    /// promise results, no prices, never expose a client, and flag unsourced legal claims with [A CONFIRMAR].
    /// Turned on by the "oab" profile.
    /// </summary>
    public bool LegalAdvertisingRules { get; set; }

    /// <summary>
    /// Podcast: whose speech the clips are about, in plain words (e.g. "the guest, the specialist who answers the
    /// questions"). Each clip must be mostly that person talking; the host's question only as a short opening hook.
    /// Empty = any speaker. Describe the role, never a client's name (this file may end up in a public repository).
    /// </summary>
    public string FocusSpeaker { get; set; } = "";

    /// <summary>Minimum share of each clip that must be the focus speaker talking (0-100).</summary>
    [Range(0, 100)]
    public int FocusSpeakerMinPercent { get; set; } = 80;

    /// <summary>ClaudeCli mode: the executable to run (a name on PATH or a full path).</summary>
    public string CliExecutable { get; set; } = "claude";

    /// <summary>ClaudeCli mode: model alias or id passed to --model. Empty = the default model of the person's plan.</summary>
    public string CliModel { get; set; } = "";

    /// <summary>ClaudeCli mode: give up on one attempt after this many minutes.</summary>
    [Range(1, 60)]
    public int CliTimeoutMinutes { get; set; } = 15;
}
