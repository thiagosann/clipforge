namespace ClipForge.Core.Models;

/// <summary>What kind of raw recording is being cut. Changes how highlights are chosen, not how they are rendered.</summary>
public enum ContentProfile
{
    /// <summary>Player commentary and voice chat over gameplay: reactions, fails, hype.</summary>
    Gameplay,

    /// <summary>Long conversation (1 h or more): complete opinions, stories, punchlines and strong claims.</summary>
    Podcast
}
