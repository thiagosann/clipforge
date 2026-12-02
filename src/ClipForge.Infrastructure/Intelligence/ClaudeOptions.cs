using System.ComponentModel.DataAnnotations;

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
}
