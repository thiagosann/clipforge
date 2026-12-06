# Podcast em cortes, sem crédito de API

O Claude do navegador (seu plano) escolhe os cortes. O resto é local: transcrição na GPU, render 9:16 com legenda, texto de publicação.

## Uso

```
.\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4"
```

**1ª vez:** transcreve (1 h de áudio leva poucos minutos na RTX 2060), grava `PROMPT-PARA-CLAUDE.md`, copia para a área de transferência e abre o claude.ai.
Cole no Claude e envie. Se o texto for grande demais para colar, anexe o arquivo.

**Salve a resposta inteira do Claude** como `highlights.json` na pasta indicada (`C:\ClipForge\Output\<nome-do-video>\`). Pode vir com texto e cerca de código em volta; o programa extrai o JSON.

**2ª vez:** rode o mesmo comando. Ele valida os cortes (25 a 60 s, 45 s entre eles, sem sobreposição, dentro do vídeo), descarta os que quebram a regra, renderiza e abre a pasta.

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
- **"does not contain a JSON object":** o `highlights.json` tem só texto. Salve a resposta completa do Claude.
- **Nenhum corte depois da validação:** o log lista o motivo de cada corte descartado. Peça ao Claude para respeitar os 45 s de espaço e a duração de 25 a 60 s.

## Com crédito de API (automático)

`CLIPFORGE_PROFILE=podcast` e a chave em `dotnet user-secrets` fazem o Worker escolher os cortes sozinho, sem o passo manual.
