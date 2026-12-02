# ClipForge — contexto do projeto

## O que é

App desktop comercial em C# (.NET 9) que transforma gameplay bruta (PS5, começando pelo GTA 6)
em Shorts/Reels/TikToks automaticamente, rodando local na máquina do usuário final, vendido para
outros criadores de conteúdo.

Pipeline: FileSystemWatcher detecta vídeo novo -> Whisper.net transcreve na GPU -> transcrição vai
pra API do Claude, que escolhe os 3 melhores momentos (JSON com start/end, título, legenda,
hashtags) -> FFmpeg corta, converte pra 9:16, queima legenda -> publica/agenda no YouTube/TikTok.

## Status atual

Esqueleto escrito (Core / Infrastructure / Worker), compila (build e 21 testes ok em 17/11) — foi escrito num
ambiente sem acesso ao NuGet. Primeira tarefa: `dotnet restore` + `dotnet build` e corrigir o que
aparecer.

## Arquitetura

- `src/ClipForge.Core` — sem dependência de infra. Interfaces (`Abstractions/Contracts.cs`),
  modelos (`Models/`), orquestrador `Pipeline/ClipPipeline.cs`.
- `src/ClipForge.Infrastructure` — implementações: `Ingestion/FolderIngestionSource.cs` (watcher),
  `Transcription/WhisperTranscriptionService.cs`, `Intelligence/ClaudeHighlightAnalyzer.cs`,
  `Video/Ffmpeg*.cs` (runner via CliWrap, probe, extração de áudio, render 9:16, legendas .ass).
- `src/ClipForge.Worker` — host (`Microsoft.Extensions.Hosting`), roda como console ou Windows
  Service. `PipelineWorker` consome o watcher e chama o pipeline.

## Decisões já tomadas (não reabrir sem motivo novo)

- **Não usar Xabe.FFmpeg**: a licença do wrapper é CC BY-NC-SA (não comercial), exigiria licença
  paga da Xabe. Uso CliWrap (MIT) chamando `ffmpeg`/`ffprobe` direto via `FfmpegRunner`.
- **Layout vertical padrão = fundo desfocado** (`VerticalLayout.BlurredBackground`), não crop
  central — crop central corta ~68% do quadro 16:9 e perde minimapa/HUD em gameplay. Crop central
  continua disponível como opção.
- **Claude API com structured outputs** (`output_config.format`, `type: json_schema`), sem beta
  header. Modelo padrão `claude-sonnet-5-5`. Validação de negócio (duração 15-60s, sem overlap,
  score 1-10) é feita em código em `ClaudeHighlightAnalyzer.Validate`, não confiar só no schema.
- Chave da API do usuário NUNCA no `appsettings.json` versionado — vai em user-secrets (dev) ou
  `%APPDATA%\ClipForge\settings.json` (prod, fora da pasta de instalação).

## Riscos conhecidos (não resolver sozinho, avisar antes de seguir)

1. **TikTok**: apps não auditados só postam em modo privado. Lançar primeiro só com YouTube é a
   aposta mais segura; TikTok fica pra depois da auditoria deles.
2. **HDR do PS5**: o filtro de tone-mapping em `FfmpegVideoRenderer.BuildFilterGraph` usa `zscale`
   (precisa de ffmpeg com `libzimg`). Se o ffmpeg da máquina não tiver isso, vídeo HDR sai lavado —
   avisar o usuário, não tentar mascarar.
3. **Transcrição sem fala**: se o vídeo não tiver narração/chat de voz, o Claude fica sem material
   bom pra escolher. Ainda não há fallback por picos de áudio/ação.
4. **Música licenciada do jogo**: pode disparar Content ID nas plataformas. Ainda não tratado.

## Próximos passos (nessa ordem)

1. `dotnet restore` && `dotnet build` na raiz — corrigir erros de compilação. As versões no
   `.csproj` estão flutuantes (`9.*`, `1.*`) só pra scaffold; fixar versões exatas depois que
   compilar.
2. Confirmar `ffmpeg`/`ffprobe` no PATH (`ffmpeg -version`).
3. Baixar um modelo ggml do Whisper (ex. `ggml-large-v3-turbo.bin`) pra `models/` e apontar em
   `Whisper:ModelPath`.
4. Configurar `Claude:ApiKey` via `dotnet user-secrets set "Claude:ApiKey" "sk-ant-..."` dentro de
   `src/ClipForge.Worker`.
5. Rodar o Worker com um vídeo curto de teste em `Pipeline:InputFolder` e validar o pipeline de
   ponta a ponta.
6. Só depois disso: testes automatizados (`ClaudeHighlightAnalyzer.Validate` e `SubtitleBuilder`
   são testáveis sem rede), interface gráfica, publisher do YouTube.

## Como trabalhar aqui

- Pode seguir sozinho em: corrigir erros de compilação, ajustar código pra bater com as APIs reais
  dos pacotes (Whisper.net, CliWrap etc.), pequenos refactors, criar testes.
- Pedir autorização antes de: trocar uma decisão da lista acima, adicionar/trocar pacote NuGet não
  previsto, mudar o layout de pastas do `.sln`, deletar qualquer coisa, ou qualquer coisa que
  mexa com custo (ex. mudar o modelo da Claude API pra um mais caro).
- Indica domínio .NET 9 / arquiteturas limpas — pode ser direto, não precisa de explicação básica.

@../bravo-contexto/CLAUDE.md
