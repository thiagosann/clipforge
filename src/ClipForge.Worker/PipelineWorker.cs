using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;
using Microsoft.Extensions.Options;

namespace ClipForge.Worker;

/// <summary>Consumes ready files from the ingestion source and runs the pipeline with bounded concurrency.</summary>
public sealed class PipelineWorker(
    IIngestionSource ingestion,
    IClipPipeline pipeline,
    IOptions<PipelineOptions> options,
    ILogger<PipelineWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Parallel.ForEachAsync(
            ingestion.WatchAsync(stoppingToken),
            new ParallelOptions { MaxDegreeOfParallelism = options.Value.MaxConcurrentJobs, CancellationToken = stoppingToken },
            async (file, ct) =>
            {
                logger.LogInformation("New gameplay detected: {File}", file);
                var job = await pipeline.RunAsync(file, ct);

                if (job.Stage == JobStage.Completed)
                    logger.LogInformation("Done: {Count} clips from {File}", job.RenderedClips.Count, Path.GetFileName(file));
                else
                    logger.LogWarning("Job for {File} ended as {Stage}: {Error}", Path.GetFileName(file), job.Stage, job.Error);
            });
    }
}
