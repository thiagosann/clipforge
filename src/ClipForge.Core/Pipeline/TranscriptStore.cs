using System.Text.Json;
using ClipForge.Core.Models;

namespace ClipForge.Core.Pipeline;

/// <summary>
/// Keeps the transcript next to the clips so a re-run (after fixing an API key, or after the manual
/// step) does not pay for an hour of Whisper again. Stale when the source video is newer than the cache.
/// </summary>
public static class TranscriptStore
{
    public const string FileName = "transcript.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public static async Task<Transcript?> TryLoadAsync(string outputDir, string sourcePath, CancellationToken cancellationToken)
    {
        var path = Path.Combine(outputDir, FileName);
        if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < File.GetLastWriteTimeUtc(sourcePath))
            return null;

        try
        {
            await using var stream = File.OpenRead(path);
            var transcript = await JsonSerializer.DeserializeAsync<Transcript>(stream, JsonOptions, cancellationToken);
            return transcript is { IsEmpty: false } ? transcript : null;
        }
        catch (JsonException)
        {
            return null; // corrupted cache: just transcribe again
        }
    }

    public static async Task SaveAsync(string outputDir, Transcript transcript, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(outputDir);
        await using var stream = File.Create(Path.Combine(outputDir, FileName));
        await JsonSerializer.SerializeAsync(stream, transcript, JsonOptions, cancellationToken);
    }
}
