using ClipForge.Core.Models;
using ClipForge.Core.Pipeline;
using ClipForge.Core.Abstractions;
using ClipForge.Infrastructure;
using ClipForge.Infrastructure.Publishing;
using ClipForge.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Config precedence (last wins): appsettings.json -> appsettings.{Env}.json -> user-secrets (dev) -> env vars (CLIPFORGE_*) -> %APPDATA%\ClipForge\settings.json
// The user's keys live OUTSIDE the install folder so updates/reinstalls never overwrite or expose them.
builder.Configuration.AddEnvironmentVariables(prefix: "CLIPFORGE_");
builder.Configuration.AddJsonFile(
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipForge", "settings.json"),
    optional: true, reloadOnChange: false);

// Content profiles: CLIPFORGE_PROFILE=podcast loads appsettings.podcast.json on top of the defaults (more clips,
// podcast editorial brief). Several can be chained: "podcast,manual" (manual = Claude in the browser picks the clips,
// no API key or credit). They contain no secrets, so they can be versioned. Unset = gameplay defaults.
var profiles = (Environment.GetEnvironmentVariable("CLIPFORGE_PROFILE") ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
foreach (var profile in profiles)
    builder.Configuration.AddJsonFile($"appsettings.{profile.ToLowerInvariant()}.json", optional: false, reloadOnChange: false);

// One-shot mode: `--once <video>` runs a single file through the pipeline and exits (used by the manual flow,
// which needs a second run after highlights.json is saved). Without it the worker watches the input folder.
var once = builder.Configuration["once"];

// `--publish-approved <pasta-do-episodio>`: sends to YouTube, as PRIVATE videos, only the clips marked ok in
// APROVACAO.csv. Needs YouTube:Enabled = true (off by default). Never part of the normal pipeline run.
var publishFolder = builder.Configuration["publish-approved"];

builder.Services.AddClipForge(builder.Configuration);
if (publishFolder is not null)
{
    using var publishHost = builder.Build();
    try
    {
        var reports = await publishHost.Services.GetRequiredService<ApprovedClipPublisher>()
            .PublishApprovedAsync(Path.GetFullPath(publishFolder), CancellationToken.None, dryRun: builder.Configuration.GetValue<bool>("dry-run"));
        foreach (var r in reports)
            Console.WriteLine($"#{r.Rank} {r.FileName}: {r.Outcome}{(r.VideoId is null ? "" : $" https://youtu.be/{r.VideoId}")}{(r.Detail is null ? "" : " - " + r.Detail)}");
        Console.WriteLine(builder.Configuration.GetValue<bool>("dry-run")
            ? "Simulação: nada foi enviado."
            : "Os vídeos enviados estão PRIVADOS. Publique pelo YouTube Studio quando quiser.");
        return reports.Any(r => r.Outcome == UploadOutcome.Failed) ? 1 : 0;
    }
    catch (PipelineException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 2;
    }
}

if (once is null)
{
    builder.Services.AddWindowsService(o => o.ServiceName = "ClipForge");
    builder.Services.AddHostedService<PipelineWorker>();
    await builder.Build().RunAsync();
    return 0;
}

using var host = builder.Build();
var job = await host.Services.GetRequiredService<IClipPipeline>().RunAsync(Path.GetFullPath(once), CancellationToken.None);
Console.WriteLine($"{job.Stage}: {job.RenderedClips.Count} clip(s){(job.Error is null ? "" : " - " + job.Error)}");
return job.Stage is JobStage.Completed or JobStage.AwaitingHighlights ? 0 : 1;
