namespace ClipForge.Infrastructure.Video;

public sealed class FfmpegOptions
{
    public const string SectionName = "Ffmpeg";

    /// <summary>
    /// Folder containing ffmpeg(.exe) and ffprobe(.exe); %VARIABLES% are expanded. Empty = PATH, then the WinGet
    /// Gyan.FFmpeg package. Put a machine-specific folder in %APPDATA%\ClipForge\settings.json, never in the repository.
    /// </summary>
    public string BinariesFolder { get; set; } = "";

    public string WorkFolder { get; set; } = Path.Combine(Path.GetTempPath(), "ClipForge");

    /// <summary>Try NVIDIA NVENC first and fall back to libx264 automatically.</summary>
    public bool PreferHardwareEncoder { get; set; } = true;

    public int OutputWidth { get; set; } = 1080;
    public int OutputHeight { get; set; } = 1920;
    public int MaxFrameRate { get; set; } = 60;

    /// <summary>Also write a short, small GIF next to each clip (preview / WhatsApp). A failed GIF never fails the clip.</summary>
    public bool PreviewGif { get; set; } = true;

    /// <summary>Length of the preview GIF, from the start of the clip (where the hook is).</summary>
    public double PreviewGifSeconds { get; set; } = 6;

    public int PreviewGifWidth { get; set; } = 360;
    public int PreviewGifFrameRate { get; set; } = 12;

    public string SubtitleFont { get; set; } = "Arial Black";
    public int SubtitleFontSize { get; set; } = 78;

    public string FfmpegPath => Resolve("ffmpeg");
    public string FfprobePath => Resolve("ffprobe");

    private string Resolve(string tool) =>
        FfmpegLocator.Resolve(tool, BinariesFolder, OperatingSystem.IsWindows(),
            Environment.GetEnvironmentVariable("PATH"), FfmpegLocator.DefaultWingetPackagesFolder());
}
