# Podcast em cortes, sem crédito de API

O Claude Code (seu plano Max, via `claude -p`) escolhe os cortes. O resto é local: transcrição na GPU, render 9:16 com legenda, texto de publicação.

## Só mandar o vídeo (automático)

**Opção 1: vigiar a pasta.** Deixe rodando e jogue o vídeo em `C:\ClipForge\Inbox`:

```
.\scripts\vigiar-podcast.ps1
```

**Opção 2: um vídeo por vez:**

```
.\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4"
```

Uma rodada só, sem copiar nem colar nada: transcreve (1 h de áudio leva poucos minutos na RTX 2060), o Claude escolhe os cortes (uns 1 a 3 min), valida (25 a 60 s, 45 s entre eles, sem sobreposição, dentro do vídeo), renderiza e abre a pasta.

Requisitos: Claude Code instalado e logado no seu plano (`claude` abre sem pedir login). O programa remove `ANTHROPIC_API_KEY` do ambiente da chamada, para não cobrar a API. Uso pessoal, na sua máquina.

## Modo manual (plano B, pelo navegador)

Se o `claude` estiver sem login ou o plano estiver no limite:

```
.\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4" -Manual
```

**1ª vez:** transcreve, grava `PROMPT-PARA-CLAUDE.md`, copia para a área de transferência e abre o claude.ai. Cole no Claude e envie (se for grande demais, anexe o arquivo). **Salve a resposta inteira** como `highlights.json` na pasta indicada (`C:\ClipForge\Output\<nome-do-video>\`; pode vir com texto e cerca de código em volta). **2ª vez:** rode o mesmo comando; ele valida e renderiza.

No modo automático o `highlights.json` também é gravado (a resposta do Claude): se existir, é reaproveitado sem nova chamada. Apague-o para refazer a escolha.

## O que sai na pasta

| Arquivo | O que é |
|---|---|
| `01_*.mp4`, `02_*.mp4`... | Cortes 9:16 com legenda queimada, do mais forte ao mais fraco |
| `PUBLICAR.md` | Título, legenda e hashtags de cada corte, para colar no Instagram, TikTok e Shorts |
| `clips.json`, `transcricao.txt` | Os mesmos dados em JSON e o que o modelo "ouviu" |
| `transcript.json` | Cache: a 2ª rodada não transcreve de novo |

## Se algo der errado

- **A transcrição demorou muito** (1 h de áudio levando perto de 1 h): rodou na CPU. O log diz `NOT the GPU`. O Whisper.net precisa das DLLs do CUDA 13; o programa as procura em `CUDA_PATH` e na pasta do Ollama. Se nenhuma existir, aponte `Whisper:CudaLibrariesFolder` para uma pasta com `cublas64_13.dll`.
- **Pouca memória de GPU:** a RTX 2060 tem 6 GB. O script descarrega os modelos do Ollama antes de rodar. Feche também jogos e o Wallpaper Engine.
- **`claude` falhou ou pediu login (modo automático):** abra o `claude` uma vez no terminal, faça login e rode de novo; ou use `-Manual`.
- **"does not contain a JSON object":** o `highlights.json` tem só texto. Salve a resposta completa do Claude.
- **Nenhum corte depois da validação:** o log lista o motivo de cada corte descartado. Peça ao Claude para respeitar os 45 s de espaço e a duração de 25 a 60 s.

## Com crédito de API

`CLIPFORGE_PROFILE=podcast` e a chave em `dotnet user-secrets` fazem o Worker usar a API da Anthropic (produto para outras pessoas: use a API, não o plano pessoal).
