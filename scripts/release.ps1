# Genera el instalador Velopack de Renuevo Presenter.
# Uso: powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -Version 0.1.0
# Deja en releases\: el Setup.exe, el paquete full y el delta (si hay versión previa).
param([Parameter(Mandatory = $true)][string]$Version)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

Write-Host "== UI =="
npm --prefix src/ui run build
if ($LASTEXITCODE -ne 0) { throw "fallo el build de la UI" }

Write-Host "== Host (self-contained win-x64) =="
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
# build limpio: garantiza que el ícono y los recursos win32 se re-embeban
if (Test-Path src/host/obj) { Remove-Item src/host/obj -Recurse -Force }
if (Test-Path src/host/bin/Release) { Remove-Item src/host/bin/Release -Recurse -Force }
dotnet publish src/host/RenuevoPresenter.Host.csproj -c Release -r win-x64 --self-contained true -o publish -p:Version=$Version
if ($LASTEXITCODE -ne 0) { throw "fallo el publish del host" }

Write-Host "== Recursos (UI compilada + FFmpeg) =="
Copy-Item src/ui/dist -Destination publish/wwwroot -Recurse -Force
New-Item -ItemType Directory -Force publish/tools | Out-Null
Copy-Item tools/ffmpeg -Destination publish/tools/ffmpeg -Recurse -Force

Write-Host "== Paquete Velopack =="
vpk pack --packId RenuevoPresenter --packVersion $Version --packDir publish `
    --mainExe RenuevoPresenter.Host.exe --packTitle "Renuevo Presenter" `
    --icon src/host/app.ico --outputDir releases
if ($LASTEXITCODE -ne 0) { throw "fallo vpk pack" }

Write-Host "Listo: releases\RenuevoPresenter-win-Setup.exe (version $Version)"
