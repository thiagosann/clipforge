# Podcast em cortes, sem crédito de API

## Rodar hoje no PC (6 passos)

1. **Atualizar o código** (PowerShell, na pasta do projeto):
   ```
   cd C:\Claude\clipforge; git fetch origin; git checkout podcast-mode; git pull
   ```
2. **Conferir as ferramentas:** `claude` deve abrir sem pedir login (feche com `/exit`), e `ffmpeg -version` deve responder.
   ```
   claude --version; ffmpeg -version | Select-Object -First 1
   ```
3. **Colocar o episódio** em `C:\ClipForge\Inbox` (ex.: `C:\ClipForge\Inbox\episodio.mp4`). Use um nome sem dados do cliente.
4. **Rodar** (perfil `podcast,cli,oab`, aplicado pelo script):
   ```
   .\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4"
   ```
5. **Pegar o resultado** em `C:\ClipForge\Output\episodio\`: os cortes `01_*.mp4`, `02_*.mp4`..., o `PUBLICAR.md` e o **`APROVACAO.csv`**. Mande o CSV ao aprovador. Ele marca `ok` ou `ajustar` em cada corte (coluna `decisao`). Nada é postado sozinho. Corte com `a_confirmar = sim` tem afirmação jurídica marcada **[A CONFIRMAR]**: confirme a fonte ou reescreva antes de aprovar.
6. **Se der erro:**
   - O log diz `NOT the GPU` ou 1 h de áudio leva perto de 1 h: o Whisper caiu na CPU. Aponte `Whisper:CudaLibrariesFolder` para a pasta com `cublas64_13.dll` (veja "Se algo der errado" abaixo).
   - O `claude` falhou ou pediu login: rode `claude`, faça login, saia com `/exit` e repita o passo 4. Ou use o plano B: `.\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4" -Manual`.
   - Para refazer só a escolha dos cortes: apague `C:\ClipForge\Output\episodio\highlights.json` e repita o passo 4. A transcrição fica em cache.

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
| `PUBLICAR.md` | Título, frase-gancho, legenda e hashtags de cada corte, para colar no Instagram, TikTok e Shorts |
| `01_*.gif`, `02_*.gif`... | Prévia curta (6 s, leve) de cada corte, para mandar no WhatsApp ao aprovador |
| `APROVACAO.csv` | Uma linha por corte (título, início/fim, frase-gancho, legenda) para o aprovador marcar `ok` ou `ajustar`. Abre no Excel |
| `clips.json`, `transcricao.txt` | Os mesmos dados em JSON e o que o modelo "ouviu" |
| `transcript.json` | Cache: a 2ª rodada não transcreve de novo |

## Se algo der errado

- **A transcrição demorou muito** (1 h de áudio levando perto de 1 h): rodou na CPU. O log diz `NOT the GPU`. O Whisper.net precisa das DLLs do CUDA 13; o programa as procura em `CUDA_PATH` e na pasta do Ollama. Se nenhuma existir, aponte `Whisper:CudaLibrariesFolder` para uma pasta com `cublas64_13.dll`.
- **Pouca memória de GPU:** a RTX 2060 tem 6 GB. O script descarrega os modelos do Ollama antes de rodar. Feche também jogos e o Wallpaper Engine.
- **`claude` falhou ou pediu login (modo automático):** abra o `claude` uma vez no terminal, faça login e rode de novo; ou use `-Manual`.
- **"does not contain a JSON object":** o `highlights.json` tem só texto. Salve a resposta completa do Claude.
- **Nenhum corte depois da validação:** o log lista o motivo de cada corte descartado. Peça ao Claude para respeitar os 45 s de espaço e a duração de 25 a 60 s.

## Regras da OAB

Os scripts ligam o perfil `oab` (`Claude:LegalAdvertisingRules`). Ele faz o Claude seguir o Provimento 205/2021: informar sem prometer resultado, sem preço, sem expor cliente, e chamar só para seguir, comentar ou compartilhar. Afirmação jurídica que não está clara na fala sai marcada `[A CONFIRMAR]`. É um filtro de primeira passada: a aprovação humana continua obrigatória. Para outro tipo de podcast, use `-SemOab`.

## Cortes centrados no especialista, não no apresentador

O perfil `oab` diz ao Claude que os cortes são do **advogado que responde às perguntas**, não do entrevistador. Pelo menos 80% de cada corte tem de ser fala dele. A pergunta do apresentador só entra como gancho curto no começo, e trecho em que o apresentador explica ou opina não entra. A transcrição não diz quem fala, então o Claude identifica isso pela conversa e escreve no `reason` (em `clips.json`) quem fala e em que proporção. Confira isso no primeiro episódio.

- Para mudar o alvo, ajuste `Claude:FocusSpeaker` (descreva o papel, nunca o nome do cliente) e `Claude:FocusSpeakerMinPercent`.
- **Episódio já processado antes desta mudança:** apague `highlights.json` na pasta de saída do episódio, senão os cortes antigos são reaproveitados.

## Episódio por link do YouTube

```
.\scripts\podcast.ps1 "https://www.youtube.com/watch?v=<id>"
```

Baixa com `yt-dlp` (instale uma vez com `winget install yt-dlp.yt-dlp`) para `C:\ClipForge\Inbox\<id>.mp4`, até 1080p, e segue o fluxo normal. A saída fica em `C:\ClipForge\Output\<id>\`. Use só com vídeos do canal do próprio escritório.

## YouTube (rascunho privado)

Depois que o aprovador marcar `ok` no `APROVACAO.csv`, os cortes aprovados podem subir para o YouTube como **vídeos privados**. Nada fica público: você publica pelo YouTube Studio quando quiser. Corte marcado `ajustar`, em branco ou com `[A CONFIRMAR]` não sobe. Rodar de novo não duplica (fica registrado em `YOUTUBE.json`). O título, a legenda e as hashtags usados são os do CSV, então o que o aprovador corrigir lá é o que vai.

**Configurar uma vez** (nada disso vai para o git):
1. No Google Cloud Console, ative a "YouTube Data API v3" e crie um cliente OAuth do tipo **App para computador**. Baixe o JSON e salve como `%APPDATA%\ClipForge\youtube-client-secret.json`.
2. Ligue o envio em `%APPDATA%\ClipForge\settings.json` (fica desligado por padrão):
   ```
   { "YouTube": { "Enabled": true } }
   ```

**Simular antes** (lista o que subiria; funciona com o envio desligado e nada sai da máquina):
```
.\scripts\youtube-privado.ps1 "C:\ClipForge\Output\episodio" -Simular
```

**Enviar os aprovados de um episódio:**
```
.\scripts\youtube-privado.ps1 "C:\ClipForge\Output\episodio"
```
Na primeira vez abre o navegador para você entrar na conta do canal. Depois o token fica em `%APPDATA%\ClipForge\youtube-token`.

Limites do YouTube: a cota diária padrão da API permite em torno de 6 envios por dia. Projetos do Google Cloud ainda não verificados podem ter os vídeos travados como privados, o que aqui não muda nada, porque já sobem privados.

## Enquadramento no rosto (câmera fixa)

Com `Pipeline:Layout = SubjectCrop`, o corte 9:16 fica centrado em quem fala, em vez do vídeo inteiro numa faixa no meio. Por enquanto a posição é fixa: `Pipeline:SubjectCenterX` vai de 0 (borda esquerda) a 1 (borda direita), por exemplo `0.35` se o apresentador fica um pouco à esquerda. Sem esse valor, o corte volta sozinho ao fundo desfocado. A detecção automática de rosto ainda não existe, porque precisa de um pacote de visão computacional novo.

## Com crédito de API

`CLIPFORGE_PROFILE=podcast` e a chave em `dotnet user-secrets` fazem o Worker usar a API da Anthropic (produto para outras pessoas: use a API, não o plano pessoal).
