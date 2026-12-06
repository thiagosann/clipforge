namespace ClipForge.Core.Models;

/// <summary>Who chooses the clips.</summary>
public enum AnalysisMode
{
    /// <summary>The Claude API, automatically. Needs an API key with credit.</summary>
    Api,

    /// <summary>A person asks a chat (Claude in the browser) using a generated prompt and saves the answer as highlights.json.</summary>
    Manual,

    /// <summary>Automatic, no API credit: runs the Claude Code CLI (<c>claude -p</c>) logged in with the person's own Claude subscription (Pro/Max). Personal use on the person's own machine.</summary>
    ClaudeCli
}
