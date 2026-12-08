<#
.SYNOPSIS
  Deixa o ClipForge vigiando a pasta Inbox: qualquer video que cair la vira cortes verticais sozinho.
.DESCRIPTION
  Perfil podcast + Claude Code (seu plano Max). Resultado de cada video em C:\ClipForge\Output\<nome>\ com os
  cortes .mp4, o PUBLICAR.md e o APROVACAO.csv (nada e postado sozinho). Deixe esta janela aberta; Ctrl+C para parar.
#>
param([string]$Inbox = 'C:\ClipForge\Inbox', [string]$OutputFolder = 'C:\ClipForge\Output')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
try { (ollama ps 2>$null | Select-Object -Skip 1) | ForEach-Object { ($_ -split '\s+')[0] } | Where-Object { $_ } | ForEach-Object { ollama stop $_ | Out-Null } } catch { }

$env:CLIPFORGE_PROFILE = 'podcast,cli,oab'
$env:CLIPFORGE_Pipeline__InputFolder = $Inbox
$env:CLIPFORGE_Pipeline__OutputFolder = $OutputFolder
Write-Host "Vigiando $Inbox. Jogue o video do podcast la. Ctrl+C para parar." -ForegroundColor Cyan
Push-Location $root
try { dotnet run -c Release --project src/ClipForge.Worker } finally { Pop-Location }
