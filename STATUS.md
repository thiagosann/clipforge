---
projeto: CLIPFORGE
tipo: status
atualizado: 2026-12-19
---
# Status: ClipForge (modo podcast rodou no episódio real; GIF, enquadramento e YouTube privado prontos para testar no PC)

- Repositório público `thiagosann/clipforge` (main em `8644202`, MIT). Branch `podcast-mode` no GitHub, sem PR nem merge.
- **19/12:** caminho do ffmpeg com o nome de usuário do Windows removido do `appsettings.json`. O ffmpeg agora é procurado no PATH e depois no pacote WinGet Gyan.FFmpeg; `Ffmpeg:BinariesFolder` aceita `%VARIAVEIS%`. Ainda aparece no histórico do git (limpar exigiria reescrever o histórico, não feito). Simulação do envio ao YouTube (`youtube-privado.ps1 -Simular`). 68 testes ok.
- **12/12, ajuste prioritário:** os cortes pegavam a fala do apresentador. O prompt agora centra cada corte no especialista que responde (`Claude:FocusSpeaker`, pelo menos 80% de fala dele, a pergunta do host só como gancho). O perfil `oab` define o alvo como o advogado. Ainda **sem diarização**: quem fala é inferido pelo Claude a partir da conversa. Diarização local (sherpa-onnx ou pyannote) seria um pacote ou ferramenta nova. `podcast.ps1` aceita link do YouTube (yt-dlp). Não foi testado com o episódio real (precisa do PC: Whisper na GPU e `claude -p` logado).
- **12/12 (noite):** GIF de prévia por corte (`Ffmpeg:PreviewGif`). Layout `SubjectCrop` (9:16 centrado no falante) com posição fixa em `Pipeline:SubjectCenterX`; sem posição, volta ao fundo desfocado. Envio ao YouTube só de cortes `ok` no `APROVACAO.csv`, sempre como vídeo privado, desligado por padrão (`YouTube:Enabled`), por comando à parte (`scripts/youtube-privado.ps1`), sem chave no repositório. 62 testes ok, incluindo render real com ffmpeg 6.1 (Linux). **Não testado no PC:** NVENC, o GIF no Windows e o login do YouTube.
- **08/12, no PC:** episódio real de cerca de 50 min, 7 cortes, GPU, `claude -p` (relato da sessão master).
- **08/12:** versões NuGet fixadas (Whisper.net 1.9.1, CliWrap 3.10.5, Microsoft.Extensions 9.0.23, Http.Resilience 9.10.0, YouTube 1.79.0.4355). **Fluxo de aprovação:** cada episódio gera `APROVACAO.csv` (título, início/fim, frase-gancho, legenda, ok/ajustar). Novo campo `hook`. **Perfil `oab`** (Provimento 205/2021, `[A CONFIRMAR]` em afirmação sem fonte), ligado por padrão nos scripts. 47 testes ok (build Linux, .NET SDK 9.0.321).
- **Roteiro "rodar hoje no PC":** topo do `PODCAST.md`.
- **Modo podcast** (`CLIPFORGE_PROFILE=podcast`): até 8 cortes de 25 a 60 s, 45 s entre eles, prompt de conversa longa, `PUBLICAR.md` + `APROVACAO.csv` + `clips.json` + `transcricao.txt` por episódio.
- **Modo automático sem API (`podcast,cli,oab`):** o Worker chama `claude -p` (plano Max). `scripts/podcast.ps1 <video>` faz um vídeo; `scripts/vigiar-podcast.ps1` vigia o Inbox. Testado ponta a ponta só com episódio sintético (87 s, 2 cortes), **antes** das mudanças de 08/12. Uso pessoal; produto para terceiros usa a API.
- **Modo manual** (plano B, `podcast.ps1 -Manual`): prompt pelo navegador, `highlights.json` volta, o Worker renderiza. O campo `hook` é opcional ali.
- **Whisper na GPU:** precisa das DLLs do CUDA 13 (acha na pasta do Ollama). 22x tempo real; avisa no log se cair na CPU.
- **API:** a chave do user-secrets (de 20/10) dá 401. Só é necessária no modo API.
- **Falta:** testar no PC o GIF, o `SubjectCrop` com um `SubjectCenterX` real e o envio privado ao YouTube (precisa do cliente OAuth); detecção automática de rosto (pacote novo, precisa de autorização, por exemplo OpenCvSharp4 ou FaceONNX); GIF para o LinkedIn.
- **Nada é postado sozinho:** `Pipeline:AutoPublish` é `false` e nenhum `IVideoPublisher` é registrado. O YouTube só recebe por comando explícito, só aprovados e só como privados.
- **Atenção (repositório público):** o `main` e o histórico ainda têm o caminho com o nome de usuário do Windows (corrigido só na `podcast-mode`).
