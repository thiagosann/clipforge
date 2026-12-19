<#
.SYNOPSIS
  Envia ao YouTube, como videos PRIVADOS, so os cortes marcados "ok" no APROVACAO.csv de um episodio.
.DESCRIPTION
  Nada e publicado: os videos ficam privados ate alguem publicar pelo YouTube Studio.
  Corte com [A CONFIRMAR] no titulo ou na legenda nao sobe, mesmo marcado ok.
  Rodar de novo nao duplica: o que ja subiu fica registrado em YOUTUBE.json na pasta do episodio.
  Configuracao unica (fora do repositorio): veja "YouTube (rascunho privado)" no PODCAST.md.
.EXAMPLE
  .\scripts\youtube-privado.ps1 "C:\ClipForge\Output\episodio" -Simular
  So lista o que subiria (funciona com o envio desligado; nada sai da maquina).
.EXAMPLE
  .\scripts\youtube-privado.ps1 "C:\ClipForge\Output\episodio"
#>
param([Parameter(Mandatory = $true)][string]$Pasta, [switch]$Simular)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$Pasta = (Resolve-Path -LiteralPath $Pasta).Path
Push-Location $root
$extra = if ($Simular) { @('--dry-run', 'true') } else { @() }
try { dotnet run -c Release --project src/ClipForge.Worker -- --publish-approved $Pasta @extra } finally { Pop-Location }
exit $LASTEXITCODE
