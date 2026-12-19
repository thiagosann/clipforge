namespace ClipForge.Infrastructure.Video;

/// <summary>
/// Finds ffmpeg/ffprobe without a machine-specific path in the versioned config:
/// 1. Ffmpeg:BinariesFolder, if set (environment variables such as %LOCALAPPDATA% are expanded);
/// 2. the PATH;
/// 3. on Windows, the newest WinGet "Gyan.FFmpeg" package under %LOCALAPPDATA%\Microsoft\WinGet\Packages.
/// Falls back to the bare name, so the error message stays "install FFmpeg or set Ffmpeg:BinariesFolder".
/// </summary>
internal static class FfmpegLocator
{
    public static string Resolve(string tool, string binariesFolder, bool isWindows, string? pathVariable, string? wingetPackagesFolder)
    {
        var exe = isWindows ? tool + ".exe" : tool;

        if (!string.IsNullOrWhiteSpace(binariesFolder))
            return Path.Combine(Environment.ExpandEnvironmentVariables(binariesFolder.Trim()), exe);

        foreach (var dir in (pathVariable ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(dir.Trim('"'), exe);
            if (File.Exists(candidate)) return exe; // on PATH: let the OS resolve it, as before
        }

        if (isWindows && !string.IsNullOrEmpty(wingetPackagesFolder) && Directory.Exists(wingetPackagesFolder))
        {
            var found = Directory.EnumerateDirectories(wingetPackagesFolder, "Gyan.FFmpeg*")
                .SelectMany(pkg => Directory.EnumerateDirectories(pkg))
                .Select(build => Path.Combine(build, "bin", exe))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (found is not null) return found;
        }

        return exe;
    }

    public static string DefaultWingetPackagesFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
}
