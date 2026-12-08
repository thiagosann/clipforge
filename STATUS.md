---
projeto: CLIPFORGE
tipo: status
atualizado: 2026-12-08
---
# Status: ClipForge (modo podcast pronto para o episódio real; falta rodar no PC)

- Repositório público `thiagosann/clipforge` (main em `8644202`, MIT). Branch `podcast-mode` no GitHub, sem PR nem merge.
- **08/12:** versões NuGet fixadas (Whisper.net 1.9.1, CliWrap 3.10.5, Microsoft.Extensions 9.0.23, Http.Resilience 9.10.0, YouTube 1.79.0.4355). **Fluxo de aprovação:** cada episódio gera `APROVACAO.csv` (título, início/fim, frase-gancho, legenda, ok/ajustar). Novo campo `hook`. **Perfil `oab`** (Provimento 205/2021, `[A CONFIRMAR]` em afirmação sem fonte), ligado por padrão nos scripts. 47 testes ok (build Linux, .NET SDK 9.0.321).
- **Roteiro "rodar hoje no PC":** topo do `PODCAST.md`.
- **Modo podcast** (`CLIPFORGE_PROFILE=podcast`): até 8 cortes de 25 a 60 s, 45 s entre eles, prompt de conversa longa, `PUBLICAR.md` + `APROVACAO.csv` + `clips.json` + `transcricao.txt` por episódio.
- **Modo automático sem API (`podcast,cli,oab`):** o Worker chama `claude -p` (plano Max). `scripts/podcast.ps1 <video>` faz um vídeo; `scripts/vigiar-podcast.ps1` vigia o Inbox. Testado ponta a ponta só com episódio sintético (87 s, 2 cortes), **antes** das mudanças de 08/12. Uso pessoal; produto para terceiros usa a API.
- **Modo manual** (plano B, `podcast.ps1 -Manual`): prompt pelo navegador, `highlights.json` volta, o Worker renderiza. O campo `hook` é opcional ali.
- **Whisper na GPU:** precisa das DLLs do CUDA 13 (acha na pasta do Ollama). 22x tempo real; avisa no log se cair na CPU.
- **API:** a chave do user-secrets (de 20/10) dá 401. Só é necessária no modo API.
- **Falta:** rodar o episódio real no PC e conferir os cortes, a legenda e o `APROVACAO.csv`; GIF para o LinkedIn; publisher do YouTube.
- **Limite:** no layout de fundo desfocado, o vídeo 16:9 ocupa só a faixa do meio. Recorte centrado em quem fala não foi feito: exige detecção de rosto (pacote novo, precisa de autorização) e validação com vídeo real.
- **Nada é postado sozinho:** `Pipeline:AutoPublish` é `false` e não há publisher configurado.
