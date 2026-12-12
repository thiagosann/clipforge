<#
.SYNOPSIS
  Podcast -> cortes verticais, sem credito de API.
.DESCRIPTION
  Padrao (automatico): transcreve na GPU, pede ao Claude Code (seu plano Max, via 'claude -p') para escolher os
  cortes, valida e renderiza 9:16 com legenda, mais PUBLICAR.md. Uma rodada so, sem copiar nem colar nada.
  Com -Manual: 1a vez grava o PROMPT-PARA-CLAUDE.md, copia e abre o claude.ai; cole la, salve a resposta como
  highlights.json e rode de novo (2a vez renderiza).
.EXAMPLE
  .\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4"
.EXAMPLE
  .\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4" -Manual
.EXAMPLE
  .\scripts\podcast.ps1 "https://www.youtube.com/watch?v=XXXXXXXXXXX"
  Baixa com yt-dlp para o Inbox (nome = id do video, sem dados do cliente) e segue o mesmo fluxo.
  Use so com videos do canal proprio do escritorio.
#>
param(
    [Parameter(Mandatory = $true)][string]$Video,
    [string]$OutputFolder = 'C:\ClipForge\Output',
    [string]$Inbox = 'C:\ClipForge\Inbox',
    [switch]$Manual,
    # Por padrao aplica as regras de publicidade da OAB (Provimento 205/2021) aos titulos e legendas.
    [switch]$SemOab
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($Video -match '^https?://') {
    if (-not (Get-Command yt-dlp -ErrorAction SilentlyContinue)) {
        throw 'yt-dlp nao encontrado. Instale com: winget install yt-dlp.yt-dlp'
    }
    New-Item -ItemType Directory -Force -Path $Inbox | Out-Null
    Write-Host "Baixando $Video ..." -ForegroundColor Cyan
    # Ate 1080p, mp4; nome pelo id do video. --print after_move:filepath devolve o caminho final.
    $baixado = yt-dlp --no-playlist -f 'bv*[height<=1080]+ba/b[height<=1080]' --merge-output-format mp4 `
        -o (Join-Path $Inbox '%(id)s.%(ext)s') --print after_move:filepath --no-simulate --no-progress $Video |
        Select-Object -Last 1
    if ($LASTEXITCODE -ne 0 -or -not $baixado -or -not (Test-Path -LiteralPath $baixado)) { throw "yt-dlp falhou ($LASTEXITCODE)." }
    $Video = $baixado
}
$Video = (Resolve-Path -LiteralPath $Video).Path
$pasta = Join-Path $OutputFolder ([IO.Path]::GetFileNameWithoutExtension($Video))
$highlights = Join-Path $pasta 'highlights.json'
$prompt = Join-Path $pasta 'PROMPT-PARA-CLAUDE.md'

# A GPU de 6 GB e disputada: modelos do Ollama carregados deixam a Whisper sem memoria.
try { (ollama ps 2>$null | Select-Object -Skip 1) | ForEach-Object { ($_ -split '\s+')[0] } | Where-Object { $_ } | ForEach-Object { ollama stop $_ | Out-Null } } catch { }

$perfil = if ($Manual) { 'podcast,manual' } else { 'podcast,cli' }
if (-not $SemOab) { $perfil += ',oab' }
$env:CLIPFORGE_PROFILE = $perfil
$env:CLIPFORGE_Pipeline__OutputFolder = $OutputFolder
Push-Location $root
try { dotnet run -c Release --project src/ClipForge.Worker -- --once $Video } finally { Pop-Location }
$codigo = $LASTEXITCODE

if ($Manual -and $codigo -eq 0 -and (Test-Path $prompt) -and -not (Test-Path $highlights)) {
    Get-Content -Raw -Encoding UTF8 $prompt | Set-Clipboard
    Start-Process 'https://claude.ai/new'
    Write-Host ''
    Write-Host 'PROXIMO PASSO' -ForegroundColor Cyan
    Write-Host '1. O prompt ja esta na area de transferencia e o claude.ai abriu. Cole (Ctrl+V) e envie.'
    Write-Host '   Se o texto for grande demais para colar, anexe o arquivo:' $prompt
    Write-Host '2. Copie a resposta inteira do Claude e salve como:' -NoNewline; Write-Host " $highlights" -ForegroundColor Yellow
    Write-Host '3. Rode este mesmo comando de novo para gerar os cortes.'
}
elseif ($codigo -eq 0) {
    Write-Host ''
    Write-Host "Cortes, PUBLICAR.md e APROVACAO.csv em: $pasta" -ForegroundColor Green
    Write-Host 'Nada foi postado. Mande o APROVACAO.csv ao aprovador (ok / ajustar por corte) antes de publicar.'
    Start-Process explorer.exe $pasta
}
if ($codigo -ne 0 -and -not $Manual) {
    Write-Host ''
    Write-Host 'Falhou. Se foi o claude (login ou limite do plano), rode com -Manual para escolher os cortes no navegador.' -ForegroundColor Yellow
}
exit $codigo
