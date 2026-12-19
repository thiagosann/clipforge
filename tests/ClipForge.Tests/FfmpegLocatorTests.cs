using ClipForge.Infrastructure.Video;

namespace ClipForge.Tests;

public class FfmpegLocatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "clipforge-loc-" + Guid.NewGuid().ToString("N"));

    public FfmpegLocatorTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch (IOException) { } }

    private string Touch(params string[] parts)
    {
        var path = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void Configured_folder_wins_and_expands_environment_variables()
    {
        Environment.SetEnvironmentVariable("CLIPFORGE_TEST_FFDIR", _root);

        var path = FfmpegLocator.Resolve("ffmpeg", "%CLIPFORGE_TEST_FFDIR%", isWindows: true, pathVariable: null, wingetPackagesFolder: null);

        Assert.Equal(Path.Combine(_root, "ffmpeg.exe"), path);
    }

    [Fact]
    public void On_the_path_the_bare_name_is_used()
    {
        var dir = Path.GetDirectoryName(Touch("bin", "ffmpeg"))!;

        Assert.Equal("ffmpeg", FfmpegLocator.Resolve("ffmpeg", "", isWindows: false, pathVariable: dir, wingetPackagesFolder: null));
    }

    [Fact]
    public void Without_path_the_winget_gyan_package_is_found()
    {
        var exe = Touch("Packages", "Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe", "ffmpeg-9.0.2-full_build", "bin", "ffprobe.exe");
        Touch("Packages", "Other.Tool_x", "v1", "bin", "ffprobe.exe");

        var path = FfmpegLocator.Resolve("ffprobe", "", isWindows: true, pathVariable: "", wingetPackagesFolder: Path.Combine(_root, "Packages"));

        Assert.Equal(exe, path);
    }

    [Fact]
    public void Nothing_found_falls_back_to_the_bare_name()
    {
        Assert.Equal("ffmpeg.exe", FfmpegLocator.Resolve("ffmpeg", " ", isWindows: true, pathVariable: "", wingetPackagesFolder: Path.Combine(_root, "nope")));
    }

    [Fact]
    public void Versioned_config_has_no_user_specific_path()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ClipForge.sln"))) dir = dir.Parent;
        var json = File.ReadAllText(Path.Combine(dir!.FullName, "src", "ClipForge.Worker", "appsettings.json"));

        Assert.DoesNotContain(@"\\Users\\", json, StringComparison.OrdinalIgnoreCase);
    }
}
