---
projeto: CLIPFORGE
tipo: status
atualizado: 2026-12-07
---
# Status: ClipForge (modo podcast automático pelo plano Max pronto; falta o episódio real)

- Repositório público `thiagosann/clipforge` (main em `8644202`, MIT). Branch `podcast-mode` enviada ao GitHub em 07/12, sem PR nem merge.
- **Modo podcast** (`CLIPFORGE_PROFILE=podcast`): até 8 cortes de 25 a 60 s, 45 s entre eles, prompt de conversa longa, `PUBLICAR.md` + `clips.json` + `transcricao.txt` por episódio.
- **Modo automático sem API (`podcast,cli`, 06/12):** o Worker chama `claude -p` (login do plano Max) para escolher os cortes. `scripts/vigiar-podcast.ps1` vigia o Inbox; `scripts/podcast.ps1 <video>` faz um vídeo. Testado ponta a ponta (episódio sintético, 87 s, 2 cortes). Só para uso pessoal; produto para terceiros usa a API.
- **Modo manual** (plano B, `podcast.ps1 -Manual`) (`podcast,manual`, script `scripts/podcast.ps1`): sem crédito de API. Transcreve, gera `PROMPT-PARA-CLAUDE.md`, o Claude do navegador responde, `highlights.json` volta e o Worker renderiza. Guia em `PODCAST.md`. Testado de ponta a ponta com episódio sintético.
- **Whisper na GPU corrigido:** estava na CPU em silêncio (1,2x tempo real; 1 h = ~1 h). O Whisper.net 1.9.1 pede CUDA 13; o programa acha as DLLs na pasta do Ollama. Agora 22x tempo real (5 min de áudio em 15 s) e avisa no log se cair na CPU.
- 42 testes ok. Cache de transcrição por episódio.
- API: a chave do user-secrets (de 20/10) dá 401. Já não bloqueia: o modo `cli` usa o plano. A chave só é necessária para o modo API.
- Falta: episódio real do podcast, GIF para o LinkedIn, publisher do YouTube, fixar versões NuGet.
- Limite: no layout de fundo desfocado o vídeo 16:9 ocupa só a faixa do meio da tela vertical.
