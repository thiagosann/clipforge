namespace ClipForge.Infrastructure.Video;

public sealed class FfmpegOptions
{
    public const string SectionName = "Ffmpeg";

    /// <summary>Folder containing ffmpeg(.exe) and ffprobe(.exe). Empty = resolve from PATH.</summary>
    public string BinariesFolder { get; set; } = "";

    public string WorkFolder { get; set; } = Path.Combine(Path.GetTempPath(), "ClipForge");

    /// <summary>Try NVIDIA NVENC first and fall back to libx264 automatically.</summary>
    public bool PreferHardwareEncoder { get; set; } = true;

    public int OutputWidth { get; set; } = 1080;
    public int OutputHeight { get; set; } = 1920;
    public int MaxFrameRate { get; set; } = 60;

    public string SubtitleFont { get; set; } = "Arial Black";
    public int SubtitleFontSize { get; set; } = 78;

    public string FfmpegPath => Resolve("ffmpeg");
    public string FfprobePath => Resolve("ffprobe");

    private string Resolve(string tool)
    {
        var exe = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        return string.IsNullOrWhiteSpace(BinariesFolder) ? exe : Path.Combine(BinariesFolder, exe);
    }
}
