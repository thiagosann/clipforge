using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClipForge.Core.Pipeline;

public interface IClipPipeline
{
    Task<PipelineJob> RunAsync(string sourcePath, CancellationToken cancellationToken);
}

/// <summary>
/// Orchestrates one source video end-to-end. Each stage only talks to an interface,
/// so any engine (Whisper, Claude, FFmpeg, YouTube) can be swapped or mocked in tests.
/// </summary>
public sealed class ClipPipeline(
    IAudioExtractor audioExtractor,
    ITranscriptionService transcriptionService,
    IHighlightAnalyzer highlightAnalyzer,
    ISubtitleBuilder subtitleBuilder,
    IVideoRenderer videoRenderer,
    IEnumerable<IVideoPublisher> publishers,
    IOptions<PipelineOptions> options,
    ILogger<ClipPipeline> logger,
    ISubjectLocator? subjectLocator = null) : IClipPipeline
{
    private readonly PipelineOptions _options = options.Value;

    public async Task<PipelineJob> RunAsync(string sourcePath, CancellationToken cancellationToken)
    {
        var job = new PipelineJob { SourcePath = sourcePath };
        using var scope = logger.BeginScope("Job {JobId} ({File})", job.Id, Path.GetFileName(sourcePath));

        string? audioPath = null;
        try
        {
            var outputDir = Path.Combine(_options.OutputFolder, Path.GetFileNameWithoutExtension(sourcePath));
            Directory.CreateDirectory(outputDir);

            var transcript = await TranscriptStore.TryLoadAsync(outputDir, sourcePath, cancellationToken);
            if (transcript is not null)
            {
                logger.LogInformation("Reusing the saved transcript ({Count} segments)", transcript.Segments.Count);
            }
            else
            {
                job.Stage = JobStage.ExtractingAudio;
                audioPath = await audioExtractor.ExtractSpeechTrackAsync(sourcePath, cancellationToken);

                job.Stage = JobStage.Transcribing;
                transcript = await transcriptionService.TranscribeAsync(audioPath, cancellationToken);
                logger.LogInformation("Transcribed {Count} segments ({Language})", transcript.Segments.Count, transcript.Language);

                if (transcript.IsEmpty)
                    throw new PipelineException("No speech detected. Highlight selection needs commentary or dialogue in the audio.");

                await TranscriptStore.SaveAsync(outputDir, transcript, cancellationToken);
            }

            job.Stage = JobStage.Analyzing;
            var analysis = await highlightAnalyzer.AnalyzeAsync(transcript, _options.HighlightCount, outputDir, cancellationToken);
            logger.LogInformation("Model {Model} selected {Count} highlights ({In} in / {Out} out tokens)",
                analysis.ModelId, analysis.Highlights.Count, analysis.InputTokens, analysis.OutputTokens);

            job.Stage = JobStage.Rendering;

            var rendered = new List<(Highlight Highlight, RenderResult Result)>();
            foreach (var highlight in analysis.Highlights)
            {
                var request = new RenderRequest
                {
                    SourcePath = sourcePath,
                    OutputPath = Path.Combine(outputDir, $"{highlight.Rank:00}_{Slugify(highlight.Title)}.mp4"),
                    StartTime = highlight.StartTime,
                    EndTime = highlight.EndTime,
                    Subtitles = subtitleBuilder.BuildCues(transcript, highlight.StartTime, highlight.EndTime),
                    Layout = _options.Layout,
                    SubjectCenterX = await LocateSubjectAsync(sourcePath, highlight, cancellationToken)
                };

                var result = await videoRenderer.RenderVerticalClipAsync(request, progress: null, cancellationToken);
                job.RenderedClips.Add(result.OutputPath);
                rendered.Add((highlight, result));
                logger.LogInformation("Rendered clip #{Rank} with {Encoder} -> {Path}", highlight.Rank, result.EncoderUsed, result.OutputPath);
            }

            var manifestItems = rendered
                .Select(r => new ClipManifestItem(r.Highlight, Path.GetFileName(r.Result.OutputPath), r.Result.FileSizeBytes))
                .ToList();
            await ClipManifest.WriteAsync(outputDir, Path.GetFileName(sourcePath), transcript, analysis.ModelId, manifestItems, cancellationToken);
            logger.LogInformation("Wrote PUBLICAR.md, clips.json and transcricao.txt to {Dir}", outputDir);

            if (_options.AutoPublish)
            {
                job.Stage = JobStage.Publishing;
                foreach (var publisher in publishers.Where(p => p.IsConfigured))
                foreach (var (highlight, result) in rendered)
                {
                    // One failing platform must not lose the rendered clips or block the others.
                    try
                    {
                        var published = await publisher.PublishAsync(new PublishRequest(result.OutputPath, highlight, null), cancellationToken);
                        logger.LogInformation("Published to {Platform}: {Id}", published.Platform, published.RemoteId);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogError(ex, "Publishing clip #{Rank} to {Platform} failed", highlight.Rank, publisher.Platform);
                    }
                }
            }

            job.Stage = JobStage.Completed;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AwaitingHighlightsException ex)
        {
            // Expected pause of the manual flow, not an error.
            job.Stage = JobStage.AwaitingHighlights;
            job.Error = ex.Message;
            logger.LogInformation("{Message}", ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Job failed at stage {Stage}", job.Stage);
            job.Stage = JobStage.Failed;
            job.Error = ex.Message;
        }
        finally
        {
            if (audioPath is not null) TryDelete(audioPath);
        }

        return job;
    }

    private static string Slugify(string value)
    {
        var chars = value.ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var slug = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length > 60 ? slug[..60] : slug;
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { /* best effort cleanup */ }
    }

    /// <summary>Only for SubjectCrop. Any failure means "unknown", and the renderer keeps the safe layout.</summary>
    private async Task<double?> LocateSubjectAsync(string sourcePath, Highlight highlight, CancellationToken cancellationToken)
    {
        if (_options.Layout != VerticalLayout.SubjectCrop) return null;
        if (subjectLocator is null)
        {
            logger.LogWarning("Layout SubjectCrop without a subject locator: clip #{Rank} uses the blurred background", highlight.Rank);
            return null;
        }

        try
        {
            var x = await subjectLocator.LocateAsync(sourcePath, highlight.StartTime, highlight.EndTime, cancellationToken);
            if (x is null || !double.IsFinite(x.Value))
            {
                logger.LogInformation("No subject found for clip #{Rank}: using the blurred background", highlight.Rank);
                return null;
            }
            return Math.Clamp(x.Value, 0, 1);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Subject locator failed for clip #{Rank}: using the blurred background", highlight.Rank);
            return null;
        }
    }
}
