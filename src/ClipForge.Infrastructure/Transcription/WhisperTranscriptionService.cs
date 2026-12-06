using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace ClipForge.Infrastructure.Transcription;

public sealed class WhisperOptions
{
    public const string SectionName = "Whisper";

    /// <summary>Path to a ggml model, e.g. ggml-large-v3-turbo.bin (best speed/quality on a dedicated GPU).</summary>
    public string ModelPath { get; set; } = "models/ggml-large-v3-turbo.bin";

    /// <summary>"auto" or an ISO code ("pt", "en"). Forcing the language avoids misdetection on noisy gameplay audio.</summary>
    public string Language { get; set; } = "auto";

    /// <summary>
    /// Folder with the CUDA 13 runtime DLLs (cublas64_13.dll...). Empty = look in CUDA_PATH and next to a local Ollama install.
    /// Whisper.net falls back to the CPU in silence when it cannot find them (about 1x real time instead of ~7x).
    /// </summary>
    public string CudaLibrariesFolder { get; set; } = "";
}

/// <summary>Finds the CUDA 13 runtime DLLs the Whisper.net CUDA build depends on, without requiring the full CUDA Toolkit.</summary>
internal static class CudaLocator
{
    public const string MarkerDll = "cublas64_13.dll";

    public static string? Find(string? configuredFolder)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(configuredFolder)) candidates.Add(configuredFolder);

        var cudaPath = Environment.GetEnvironmentVariable("CUDA_PATH");
        if (!string.IsNullOrWhiteSpace(cudaPath)) { candidates.Add(Path.Combine(cudaPath, "bin", "x64")); candidates.Add(Path.Combine(cudaPath, "bin")); }

        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        candidates.Add(Path.Combine(localApp, "Programs", "Ollama", "lib", "ollama", "cuda_v13")); // ships the CUDA 13 DLLs

        return candidates.FirstOrDefault(dir => File.Exists(Path.Combine(dir, MarkerDll)));
    }

    /// <summary>Makes the folder visible to the native loader of this process only (no machine-wide change).</summary>
    public static void AddToProcessPath(string folder)
    {
        var current = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!current.Split(Path.PathSeparator).Contains(folder, StringComparer.OrdinalIgnoreCase))
            Environment.SetEnvironmentVariable("PATH", folder + Path.PathSeparator + current);
    }
}

/// <summary>
/// Local transcription with Whisper.net. The factory (model weights in VRAM) is created once and reused;
/// processors are cheap and created per file. Not thread-safe across concurrent files: guarded by a semaphore.
/// </summary>
public sealed class WhisperTranscriptionService : ITranscriptionService, IDisposable
{
    private readonly WhisperOptions _options;
    private readonly ILogger<WhisperTranscriptionService> _logger;
    private readonly Lazy<WhisperFactory> _factory;
    private readonly SemaphoreSlim _gpuGate = new(1, 1);

    public WhisperTranscriptionService(IOptions<WhisperOptions> options, ILogger<WhisperTranscriptionService> logger)
    {
        _options = options.Value;
        _logger = logger;

        // Prefer CUDA, fall back to CPU when no compatible NVIDIA GPU/driver is present.
        RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cuda, RuntimeLibrary.Cpu];

        if (OperatingSystem.IsWindows() && CudaLocator.Find(_options.CudaLibrariesFolder) is { } cudaFolder)
        {
            CudaLocator.AddToProcessPath(cudaFolder);
            _logger.LogInformation("CUDA runtime found in {Folder}", cudaFolder);
        }

        _factory = new Lazy<WhisperFactory>(() =>
        {
            if (!File.Exists(_options.ModelPath))
                throw new PipelineException($"Whisper model not found at '{_options.ModelPath}'.");

            var factory = WhisperFactory.FromPath(_options.ModelPath);
            var runtime = RuntimeOptions.LoadedLibrary;
            if (runtime == RuntimeLibrary.Cuda)
                _logger.LogInformation("Whisper model loaded: {Model} on the GPU (CUDA)", Path.GetFileName(_options.ModelPath));
            else
                _logger.LogWarning(
                    "Whisper model loaded: {Model} on {Runtime}, NOT the GPU: expect about 1x real time (a 1 h episode takes ~1 h). " +
                    "Install the CUDA 13 runtime or set Whisper:CudaLibrariesFolder to a folder with {Dll}.",
                    Path.GetFileName(_options.ModelPath), runtime?.ToString() ?? "CPU", CudaLocator.MarkerDll);
            return factory;
        });
    }

    public async Task<Transcript> TranscribeAsync(string audioPath, CancellationToken cancellationToken)
    {
        await _gpuGate.WaitAsync(cancellationToken);
        try
        {
            using var processor = _factory.Value.CreateBuilder()
                .WithLanguage(_options.Language)
                .Build();

            await using var audio = File.OpenRead(audioPath);

            var segments = new List<TranscriptSegment>();
            string language = _options.Language;
            var nextProgressLog = TimeSpan.FromMinutes(5); // a 1 h episode takes minutes: show it is alive

            await foreach (var result in processor.ProcessAsync(audio, cancellationToken))
            {
                var text = result.Text.Trim();
                if (text.Length == 0 || IsNoise(text)) continue;

                language = result.Language ?? language;
                segments.Add(new TranscriptSegment(segments.Count, result.Start, result.End, text));

                if (result.End >= nextProgressLog)
                {
                    _logger.LogInformation("Transcribed up to {Minutes:F0} min ({Count} segments so far)", result.End.TotalMinutes, segments.Count);
                    nextProgressLog = result.End + TimeSpan.FromMinutes(5);
                }
            }

            // 16 kHz * 16-bit mono = 32,000 bytes per second (minus the 44-byte WAV header).
            var duration = TimeSpan.FromSeconds(Math.Max(0, new FileInfo(audioPath).Length - 44) / 32000.0);
            return new Transcript(language, duration, segments);
        }
        finally
        {
            _gpuGate.Release();
        }
    }

    // Whisper hallucinates these on music/silence, which is most of a gameplay track.
    private static bool IsNoise(string text) =>
        text is "[Music]" or "[MUSIC]" or "(music)" or "[BLANK_AUDIO]" or "[Música]" or "♪" ||
        text.All(c => c == '♪' || char.IsWhiteSpace(c) || char.IsPunctuation(c));

    public void Dispose()
    {
        if (_factory.IsValueCreated) _factory.Value.Dispose();
        _gpuGate.Dispose();
    }
}
