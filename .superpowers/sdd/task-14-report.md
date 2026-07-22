# Task 14 report: FfmpegTools — rutas embebidas de FFmpeg/FFprobe

(Task 2 del plan `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-queue.md` — numerado 14 en este repo, continuando `.superpowers/sdd/task-13-report.md`.)

## Status

Implementada la Task 2 del plan de biblioteca multimedia/cola FFmpeg: `Renuevo.Presenter.Ffmpeg.FfmpegTools`, dos propiedades estáticas de solo lectura que devuelven las rutas esperadas a los ejecutables embebidos de FFmpeg y FFprobe.

## Changes

- Creado `src/Renuevo.Presenter/Ffmpeg/FfmpegTools.cs` con dos propiedades estáticas readonly que construyen rutas desde `AppContext.BaseDirectory`.
- No se requiere test dedicado (dos constantes sin lógica condicional; el comportamiento se ejercita indirectamente en Task 3 vía `MediaProbe`).

## Archivos

- `src/Renuevo.Presenter/Ffmpeg/FfmpegTools.cs` (nuevo)

## Build

- Comando: `dotnet restore RenuevoPresenter.slnx --locked-mode` — completó exitosamente.
- Comando: `dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false`
- Resultado: **0 advertencias, 0 errores** — `Compilación correcta`.
- Duración: 10.19 s.

## Verificación

- `git diff --check` — sin problemas de espacios en blanco.
- `git status --short` — ningún archivo sin seguimiento ni cambios sin staged después del commit.
- Commit: **62c6dfb** (`build: resolve embedded FFmpeg/FFprobe paths`).
- Rama: `stage3-media-library` (worktree aislado, no `main`).
- Push: **no ejecutado** — el commit es local únicamente como requerido.

## Concerns

- Ninguno. La sintaxis de rutas y namespaces coincide con el patrón establecido en `ProcessRunner.cs`.
