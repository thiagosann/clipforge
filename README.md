# ClipForge

Pipeline local que transforma gameplay bruta em Shorts/Reels/TikToks: ingestão → transcrição (Whisper, GPU) → seleção de momentos (Claude API) → render 9:16 com legendas (FFmpeg/NVENC) → publicação.

## Estrutura

```
ClipForge.sln
├─ src/ClipForge.Core             # Sem dependências de infra
│  ├─ Abstractions/Contracts.cs   # IIngestionSource, IAudioExtractor, ITranscriptionService,
│  │                              # IHighlightAnalyzer, IVideoRenderer, IMediaProbe, IVideoPublisher...
│  ├─ Models/                     # Transcript, Highlight, RenderRequest, PipelineJob
│  └─ Pipeline/                   # ClipPipeline (orquestrador), SubtitleBuilder, PipelineOptions
├─ src/ClipForge.Infrastructure   # Implementações concretas
│  ├─ Ingestion/                  # FolderIngestionSource (FileSystemWatcher + espera arquivo estabilizar)
│  ├─ Transcription/              # WhisperTranscriptionService (CUDA → CPU fallback)
│  ├─ Intelligence/               # ClaudeHighlightAnalyzer (structured outputs + validação)
│  ├─ Video/                      # FfmpegRunner (CliWrap), probe, extração de áudio, renderer 9:16, .ass
│  └─ DependencyInjection.cs      # AddClipForge(): DI, options, HttpClient resiliente
└─ src/ClipForge.Worker           # Host headless (console ou Windows Service)
```

Próximo projeto a entrar: `ClipForge.Desktop` (Avalonia ou WPF) referenciando Core + Infrastructure, e `tests/ClipForge.Tests` (xUnit) — `ClaudeHighlightAnalyzer.Validate` e `SubtitleBuilder` já são testáveis sem rede.

## Pré-requisitos

- .NET 9 SDK
- FFmpeg no PATH, ou instalado pelo WinGet (`winget install Gyan.FFmpeg`, encontrado sozinho), ou `Ffmpeg:BinariesFolder` em `%APPDATA%\ClipForge\settings.json`. Para HDR do PS5, um build com `libzimg` (ex.: builds "full" do gyan.dev).
- Driver NVIDIA + CUDA 12 runtime para Whisper na GPU e NVENC.
- Modelo Whisper ggml, ex. `ggml-large-v3-turbo.bin`, em `models/`.

## Configuração das chaves

Nunca em `appsettings.json` versionado. Em dev:

```
cd src/ClipForge.Worker
dotnet user-secrets set "Claude:ApiKey" "sk-ant-..."
```

Em produção o usuário final coloca as chaves em `%APPDATA%\ClipForge\settings.json` (fora da pasta de instalação). Antes de vender, troque por armazenamento cifrado (DPAPI / Windows Credential Manager) atrás de uma interface `ISecretStore`.

## Rodar

```
dotnet restore
dotnet run --project src/ClipForge.Worker
```

Solte um .mp4/.mkv em `Pipeline:InputFolder`. Os cortes saem em `Pipeline:OutputFolder/<nome-do-video>/`.

## Observações

- Versões NuGet estão flutuantes (`1.*`, `9.*`) só para o scaffold. Fixe-as antes de distribuir.
- Este código compila (build e 21 testes ok em 17/11); os grafos de filtro do FFmpeg (blur e crop) foram testados com ffmpeg 6.1.
