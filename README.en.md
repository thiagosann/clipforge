# ClipForge

A local pipeline that turns raw gameplay recordings into Shorts, Reels and TikToks, automatically.

**Flow:** ingestion (folder watcher) → transcription (Whisper, GPU) → moment selection (Claude API, structured output) → 9:16 render with burned-in subtitles (FFmpeg, NVENC) → publishing (planned).

The app runs on the creator's own machine. Videos never leave it except for the transcript sent to the Claude API.

> Status: the solution compiles and the unit tests pass (21 tests). The end-to-end pipeline is still under development.

## Project layout

```
ClipForge.sln
├─ src/ClipForge.Core             # No infrastructure dependencies
│  ├─ Abstractions/               # Interfaces: ingestion, transcription, analyzer, renderer, probe, publisher
│  ├─ Models/                     # Transcript, Highlight, RenderRequest, PipelineJob
│  └─ Pipeline/                   # ClipPipeline (orchestrator), SubtitleBuilder, PipelineOptions
├─ src/ClipForge.Infrastructure   # Concrete implementations
│  ├─ Ingestion/                  # FileSystemWatcher source; waits for the file to finish writing
│  ├─ Transcription/              # Whisper (CUDA, falls back to CPU)
│  ├─ Intelligence/               # Claude highlight analyzer (structured output + business validation)
│  └─ Video/                      # FFmpeg runner (CliWrap), probe, audio extraction, 9:16 renderer, .ass subtitles
├─ src/ClipForge.Worker           # Headless host (console or Windows Service)
└─ tests/ClipForge.Tests          # xUnit tests
```

## Requirements

- .NET 9 SDK
- FFmpeg and FFprobe on the PATH (or set `Ffmpeg:BinariesFolder`). For HDR footage from PS5, use a build with `libzimg` (for example the "full" build from gyan.dev).
- NVIDIA driver and CUDA 12 runtime for GPU transcription and NVENC encoding (optional: CPU works, slower).
- A Whisper ggml model, for example `ggml-large-v3-turbo.bin`, placed in `models/`.

## Run it from scratch

```bash
git clone <repository-url> clipforge
cd clipforge

# Build and test
dotnet restore
dotnet build
dotnet test

# Configure the Claude API key (never commit it)
cd src/ClipForge.Worker
dotnet user-secrets set "Claude:ApiKey" "<your-key>"

# Run the worker
dotnet run
```

Set the model path in `Whisper:ModelPath` (see `appsettings.json`).

## Configuration and secrets

- Do not store API keys in `appsettings.json` or any versioned file.
- In development, use `dotnet user-secrets`.
- In production, the key goes to `%APPDATA%\ClipForge\settings.json`, outside the install folder.

## Known limitations

- **TikTok:** unaudited apps can only post in private mode. The first release targets YouTube only.
- **HDR:** tone mapping needs FFmpeg with `libzimg`. Without it, HDR footage looks washed out, and the user is warned.
- **Silent footage:** videos without narration give the model little to choose from. There is no audio-peak fallback yet.
- **Licensed in-game music:** can trigger Content ID claims on the platforms. Not handled yet.

## License

To be defined.
