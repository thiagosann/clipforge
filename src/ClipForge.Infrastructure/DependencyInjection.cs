using System.Net.Http.Headers;
using ClipForge.Core.Abstractions;
using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;
using ClipForge.Infrastructure.Ingestion;
using ClipForge.Infrastructure.Intelligence;
using ClipForge.Infrastructure.Publishing;
using ClipForge.Infrastructure.Transcription;
using ClipForge.Infrastructure.Video;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace ClipForge.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddClipForge(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PipelineOptions>().Bind(configuration.GetSection(PipelineOptions.SectionName)).ValidateOnStart();
        services.AddOptions<WhisperOptions>().Bind(configuration.GetSection(WhisperOptions.SectionName));
        services.AddOptions<FfmpegOptions>().Bind(configuration.GetSection(FfmpegOptions.SectionName));
        var mode = configuration.GetValue<AnalysisMode>($"{PipelineOptions.SectionName}:{nameof(PipelineOptions.AnalysisMode)}");
        var noApiKey = mode is AnalysisMode.Manual or AnalysisMode.ClaudeCli;
        var claudeOptions = services.AddOptions<ClaudeOptions>().Bind(configuration.GetSection(ClaudeOptions.SectionName));
        if (!noApiKey)
            claudeOptions.ValidateDataAnnotations().ValidateOnStart(); // fail fast at startup if the user has not configured their API key

        // Core
        services.AddSingleton<ISubtitleBuilder>(_ => new SubtitleBuilder(maxWordsPerCue: 3));
        services.AddSingleton<IClipPipeline, ClipPipeline>();

        // Ingestion / media
        services.AddSingleton<IIngestionSource, FolderIngestionSource>();
        services.AddSingleton<FfmpegRunner>();
        services.AddSingleton<IMediaProbe, FfprobeMediaProbe>();
        services.AddSingleton<IAudioExtractor, FfmpegAudioExtractor>();
        services.AddSingleton<IVideoRenderer, FfmpegVideoRenderer>();
        services.AddSingleton<ISubjectLocator, FixedSubjectLocator>();

        // Transcription (singleton: keeps the model loaded in VRAM)
        services.AddSingleton<ITranscriptionService, WhisperTranscriptionService>();

        // Intelligence: the API (typed HttpClient with retries, breaker and timeouts) the Claude Code CLI on the person's own subscription, or the manual browser flow (no key, no credit).
        if (mode == AnalysisMode.Manual)
        {
            services.AddSingleton<IHighlightAnalyzer, ManualHighlightAnalyzer>();
        }
        else if (mode == AnalysisMode.ClaudeCli)
        {
            services.AddSingleton<IHighlightAnalyzer, ClaudeCliHighlightAnalyzer>();
        }
        else
        {
            services.AddHttpClient<IHighlightAnalyzer, ClaudeHighlightAnalyzer>((sp, client) =>
            {
                var claude = sp.GetRequiredService<IOptions<ClaudeOptions>>().Value;
                client.BaseAddress = new Uri(claude.BaseUrl);
                client.DefaultRequestHeaders.Add("x-api-key", claude.ApiKey);
                client.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                client.Timeout = Timeout.InfiniteTimeSpan; // the resilience pipeline owns timeouts
            })
            .AddStandardResilienceHandler(o =>
            {
                // Defaults (10 s per attempt) are far too short for an LLM reading a long transcript.
                o.AttemptTimeout.Timeout = TimeSpan.FromMinutes(4);
                o.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(12);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromMinutes(8); // must be >= 2x attempt timeout
                o.Retry.MaxRetryAttempts = 4;
                o.Retry.UseJitter = true;
                o.Retry.Delay = TimeSpan.FromSeconds(3);
            });
        }

        // Distribution: no IVideoPublisher is registered, so the pipeline never posts by itself. YouTube is a separate,
        // explicit command (--publish-approved) that sends only clips marked ok in APROVACAO.csv, as private videos.
        services.AddOptions<YouTubeOptions>().Bind(configuration.GetSection(YouTubeOptions.SectionName));
        services.AddSingleton<IYouTubeUploader, GoogleYouTubeUploader>();
        services.AddSingleton<ApprovedClipPublisher>();

        return services;
    }
}
