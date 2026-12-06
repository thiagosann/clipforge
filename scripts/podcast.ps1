<#
.SYNOPSIS
  Podcast -> cortes verticais, sem credito de API: o Claude do navegador escolhe os cortes.
.DESCRIPTION
  1a vez (sem highlights.json): transcreve na GPU, grava o PROMPT-PARA-CLAUDE.md, copia para a area de
  transferencia e abre o claude.ai. Cole la, copie a resposta (JSON) e salve como highlights.json na pasta indicada.
  2a vez (com highlights.json): valida os cortes e renderiza 9:16 com legenda, mais PUBLICAR.md.
.EXAMPLE
  .\scripts\podcast.ps1 "C:\ClipForge\Inbox\episodio.mp4"
#>
param(
    [Parameter(Mandatory = $true)][string]$Video,
    [string]$OutputFolder = 'C:\ClipForge\Output'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$Video = (Resolve-Path -LiteralPath $Video).Path
$pasta = Join-Path $OutputFolder ([IO.Path]::GetFileNameWithoutExtension($Video))
$highlights = Join-Path $pasta 'highlights.json'
$prompt = Join-Path $pasta 'PROMPT-PARA-CLAUDE.md'

# A GPU de 6 GB e disputada: modelos do Ollama carregados deixam a Whisper sem memoria.
try { (ollama ps 2>$null | Select-Object -Skip 1) | ForEach-Object { ($_ -split '\s+')[0] } | Where-Object { $_ } | ForEach-Object { ollama stop $_ | Out-Null } } catch { }

$env:CLIPFORGE_PROFILE = 'podcast,manual'
$env:CLIPFORGE_Pipeline__OutputFolder = $OutputFolder
Push-Location $root
try { dotnet run -c Release --project src/ClipForge.Worker -- --once $Video } finally { Pop-Location }
$codigo = $LASTEXITCODE

if ($codigo -eq 0 -and (Test-Path $prompt) -and -not (Test-Path $highlights)) {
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
    Write-Host "Cortes e PUBLICAR.md em: $pasta" -ForegroundColor Green
    Start-Process explorer.exe $pasta
}
exit $codigo
