---
projeto: CLIPFORGE
tipo: status
atualizado: 2026-12-06
---
# Status: ClipForge (modo podcast manual pronto; falta o episódio real)

- Repositório público `thiagosann/clipforge` (main em `8644202`, MIT). Branch `podcast-mode`: só local, commitada, sem push.
- **Modo podcast** (`CLIPFORGE_PROFILE=podcast`): até 8 cortes de 25 a 60 s, 45 s entre eles, prompt de conversa longa, `PUBLICAR.md` + `clips.json` + `transcricao.txt` por episódio.
- **Modo manual** (`podcast,manual`, script `scripts/podcast.ps1`): sem crédito de API. Transcreve, gera `PROMPT-PARA-CLAUDE.md`, o Claude do navegador responde, `highlights.json` volta e o Worker renderiza. Guia em `PODCAST.md`. Testado de ponta a ponta com episódio sintético.
- **Whisper na GPU corrigido:** estava na CPU em silêncio (1,2x tempo real; 1 h = ~1 h). O Whisper.net 1.9.1 pede CUDA 13; o programa acha as DLLs na pasta do Ollama. Agora 22x tempo real (5 min de áudio em 15 s) e avisa no log se cair na CPU.
- 40 testes ok. Cache de transcrição por episódio.
- API: a chave do user-secrets (de 20/10) dá 401. Só precisa de chave nova e crédito para o modo automático.
- Falta: episódio real do podcast, GIF para o LinkedIn, publisher do YouTube, fixar versões NuGet.
- Limite: no layout de fundo desfocado o vídeo 16:9 ocupa só a faixa do meio da tela vertical.
