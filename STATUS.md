---
projeto: CLIPFORGE
tipo: status
atualizado: 2026-12-06
---
# Status: ClipForge (modo podcast pronto, falta chave da API)

- Repositório público `thiagosann/clipforge` (main em `8644202`, licença MIT). Branch `podcast-mode`: só local, ainda sem push.
- Modo podcast (`CLIPFORGE_PROFILE=podcast`): até 8 cortes de 25 a 60 s, 45 s de espaço entre eles, prompt próprio para conversa longa, `PUBLICAR.md` + `clips.json` + `transcricao.txt` por episódio. Build e 29 testes ok.
- Testado de ponta a ponta com Claude simulado (episódio sintético de 5 min): Whisper na GPU, render 9:16 com NVENC e legenda, arquivos de publicação. Funcionou.
- **Bloqueio:** a Claude API responde 401 "invalid x-api-key" com a chave do user-secrets (de 20/10). Falta o Thiago gerar uma chave nova e colocar crédito.
- Falta: episódio real, GIF para o LinkedIn, publisher do YouTube, fixar versões NuGet.
- Limite conhecido: no layout de fundo desfocado o vídeo 16:9 ocupa só a faixa do meio da tela vertical.
