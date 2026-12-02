using ClipForge.Infrastructure;
using ClipForge.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Config precedence (last wins): appsettings.json -> appsettings.{Env}.json -> user-secrets (dev) -> env vars (CLIPFORGE_*) -> %APPDATA%\ClipForge\settings.json
// The user's keys live OUTSIDE the install folder so updates/reinstalls never overwrite or expose them.
builder.Configuration.AddEnvironmentVariables(prefix: "CLIPFORGE_");
builder.Configuration.AddJsonFile(
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipForge", "settings.json"),
    optional: true, reloadOnChange: false);

builder.Services.AddWindowsService(o => o.ServiceName = "ClipForge");
builder.Services.AddClipForge(builder.Configuration);
builder.Services.AddHostedService<PipelineWorker>();

await builder.Build().RunAsync();
