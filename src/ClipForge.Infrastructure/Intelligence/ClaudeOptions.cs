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
}
