# Reinicio de Renuevo Presenter v2 sobre el mismo repositorio.
# Ejecutar en PowerShell desde C:\Users\pmpel\projects\renuevo-presenter
# Conserva: .git, docs/decisions.md. Todo lo demás va a _to_delete\ (borrarla a mano después).

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# 1. Lock huérfano dejado por una sesión remota y worktrees colgados
Remove-Item -Force .git\index.lock -ErrorAction SilentlyContinue
git worktree prune
git branch -D stage3-media-library stage3b-playback-profiles 2>$null

# 2. Mover todo menos .git, docs\decisions.md y este script a _to_delete
New-Item -ItemType Directory -Force _to_delete | Out-Null
Get-ChildItem -Force | Where-Object { $_.Name -notin @('.git', '_to_delete', 'docs', 'reset-v2.ps1') } |
    ForEach-Object { Move-Item -Force $_.FullName _to_delete\ }
New-Item -ItemType Directory -Force _to_delete\docs | Out-Null
Get-ChildItem -Force docs | Where-Object { $_.Name -ne 'decisions.md' } |
    ForEach-Object { Move-Item -Force $_.FullName _to_delete\docs\ }

# 3. Commit de reinicio (historial anterior intacto)
@'
_to_delete/
'@ | Set-Content -Encoding utf8 .gitignore
git add -A
git commit -m "chore: reset repository for Renuevo Presenter v2

The previous WPF implementation is kept only in history. The new design
starts from docs/decisions.md (stack closed 2026-08-22)."

Remove-Item reset-v2.ps1
git log -2 --oneline
Write-Host "Listo. Borrá la carpeta _to_delete cuando quieras."
