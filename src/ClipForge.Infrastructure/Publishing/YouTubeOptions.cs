namespace ClipForge.Infrastructure.Publishing;

/// <summary>
/// YouTube upload of APPROVED clips, always as private videos (the person publishes them by hand in YouTube Studio).
/// Off by default. The OAuth client file and the saved token live outside the repository, in %APPDATA%\ClipForge.
/// </summary>
public sealed class YouTubeOptions
{
    public const string SectionName = "YouTube";

    /// <summary>Must be turned on deliberately (e.g. in %APPDATA%\ClipForge\settings.json). False = nothing is ever sent.</summary>
    public bool Enabled { get; set; }

    /// <summary>OAuth "Desktop app" client downloaded from Google Cloud Console. Never inside the repository.</summary>
    public string ClientSecretsPath { get; set; } = Path.Combine(AppData, "youtube-client-secret.json");

    /// <summary>Where the refresh token is kept after the first browser login.</summary>
    public string TokenFolder { get; set; } = Path.Combine(AppData, "youtube-token");

    /// <summary>YouTube category id. 27 = Education.</summary>
    public string CategoryId { get; set; } = "27";

    private static string AppData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipForge");
}
