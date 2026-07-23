# Cierre de la etapa 3A — biblioteca multimedia y cola FFmpeg (importación, biblioteca, cola)

Fecha: 2026-07-23

Rama: `stage3-media-library` (worktree `c:\Users\pmpel\projects\renuevo-presenter-stage3`, aislado de `main`)

Ejecutado con `superpowers:subagent-driven-development` (implementador + revisor de tarea por cada task, más una revisión final de todo el branch), sobre el plan `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3a.md` (Tasks 1 a 9) y el diseño aprobado `docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md`.

## Qué quedó implementado

Las 9 tasks del plan 3A, en orden, cada una con TDD (RED/GREEN real) donde el plan lo pedía y con revisión independiente después de cada una:

1. **`Ffmpeg/ProcessRunner.cs`** — ejecución segura de procesos externos (`ProcessStartInfo.ArgumentList`, nunca shell), captura de stdout/stderr acotada, cancelación (`Process.Kill(entireProcessTree: true)`), timeout distinguible de cancelación externa.
2. **`Ffmpeg/FfmpegTools.cs`** — rutas de `ffmpeg.exe`/`ffprobe.exe` embebidos (`tools/ffmpeg/`).
3. **`Ffmpeg/MediaProbe.cs`** — parseo puro de JSON de FFprobe + `InspectAsync` sobre `ProcessRunner`.
4. **`Library/MediaRecord.cs`, `MediaJobRecord.cs`, `MediaLibrary.cs`** + DDL nuevo (`media`, `ffmpeg_jobs`) en `LibraryDatabase.cs` — mismo patrón SQL sin ORM que `SongLibrary`/`PlaylistLibrary`/`BibleLibrary`.
5. **`Ffmpeg/MediaImporter.cs`** — copia validada del archivo elegido por el operador sin tocar jamás el original, límite de 2 GB, limpieza total de `tmp\` ante cualquier falla (incluido el caso de archivo `ReadOnly`).
6. **`Ffmpeg/MediaNormalizationQueue.cs`** — cola que procesa un job de máster a la vez, nunca mientras haya una salida (pública o escenario) abierta, cancela y reencola de inmediato si se abre una salida durante el procesamiento, resiliente a que el propio manejo de fallas falle.
7. **`App.xaml.cs`** — recuperación al iniciar (`ResetRunningJobsToQueued` → borrar `media\tmp\` → recién ahí construir la cola) y orden seguro de cierre (la cola se libera antes que `LibraryDatabase`).
8. **`MainWindow.xaml`/`.xaml.cs`** — panel "Cola multimedia" activado (lista con estado, mensaje de error, botón "Reintentar"), botón "Importar medio…", notificación a la cola en todos los puntos donde cambia el estado de las salidas (abrir, cerrar, cierre directo de la ventana). "Elegir MP4…"/`OnSelectBackground` queda intacto y convive con lo nuevo, tal como exige el plan para esta task.
9. **`tests/.../MediaProbeRealFfmpegTests.cs`** — prueba opcional contra FFprobe real, marcada `RequiresRealFfmpeg`, se salta sola (sin fallar) si el binario no está presente; no se obtuvieron binarios reales en esta sesión (no correspondía).

### Trabajo adicional no planeado, pero necesario y aprobado explícitamente por el usuario

Durante la revisión de Task 6 apareció evidencia **reproducible** (no sólo teórica) de que `LibraryDatabase.Connection` no era segura para acceso concurrente: excepciones internas de SQLite (`NullReferenceException`, `ArgumentOutOfRangeException`, cuelgues) al correr la suite repetidamente, causadas por el hilo de fondo de la cola tocando la misma conexión que el hilo principal/tests. Es un problema preexistente de las etapas 1/2, no introducido por 3A, pero 3A es la primera en ejercitarlo con concurrencia real. Se presentó la evidencia al usuario con opciones concretas; eligió corregirlo ahora. Se agregó un lock (`LibraryDatabase.ConnectionLock`) alrededor de **todo** acceso a la conexión compartida en las 4 clases de biblioteca (`SongLibrary`, `PlaylistLibrary`, `BibleLibrary`, `MediaLibrary`), verificado con un test de estrés real (16 workers concurrentes) que reprodujo la falla en RED y quedó estable en GREEN. Una revisión final del branch completo encontró que tres helpers de test todavía evadían ese mismo lock; se corrigió también.

## Evidencia de verificación final (esta sesión, fresca)

```
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
  → OK .NET SDK 10.0.302 / OK git version 2.54.0.windows.1 / Entorno mínimo listo.

dotnet restore RenuevoPresenter.slnx --locked-mode
  → Restaurado sin errores (2 proyectos).

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 89, Omitido: 0, Total: 89, Duración: 3 s

git diff --check
  → exit code 0 (limpio)

git status --short
  → (vacío, working tree limpio)
```

(89 tests: 88 al cierre de Task 8, +1 de Task 9 — la prueba opcional con FFprobe real, que en este entorno se salta sin fallar por no haber binarios instalados.)

## Prueba manual

**No se realizó ninguna prueba manual interactiva de la UI en esta sesión** (entorno no interactivo, sin capacidad de manejar `OpenFileDialog`, ver la lista en vivo, ni abrir una salida en un monitor real). Esto se declaró explícitamente en el reporte de Task 8 (`task-20-report.md`) en vez de inventarse. Lo único verificado en ese sentido fue que `dotnet run` no crashea al lanzar.

La prueba manual que describe el plan (importar un video real con salidas cerradas, confirmar "Pendiente"→"Listo"; abrir una salida mientras un job corre y confirmar que vuelve a "Pendiente" sin corromper nada) **queda pendiente** y requiere un operador humano con GUI. No se afirma en ningún reporte de esta sesión que haya ocurrido.

## Explícitamente fuera de alcance de esta sesión

- **Plan 3B** (perfiles Bajo consumo/Alta calidad, generación de variante 720p, reemplazo de "Elegir MP4…" por reproducción desde la biblioteca) — no se tocó, según lo pedido. `MediaNormalizationQueue`/`MediaLibrary` sólo implementan `kind=master`; `variant_720p` existe únicamente como columna de esquema nullable (ya prevista por el diseño, sección 4) sin ninguna lógica que la use.
- **Aceptación física N3060** (`docs/testing/n3060-prototype-acceptance.md`) — sigue pendiente. Ningún commit, comentario ni reporte de esta sesión afirma que el prototipo o la etapa 3 estén listos para uso en vivo, ni hace ninguna afirmación de rendimiento en el equipo mínimo.
- Prueba manual interactiva de la UI (ver sección anterior).
- No se descargaron ni commitearon binarios de FFmpeg/FFprobe reales.

## Commits locales creados en esta sesión (orden cronológico, todos en `stage3-media-library`)

```
0e70797 feat: run external processes safely with capture, cancellation, and timeout
bd9f441 fix: await drain tasks on every RunAsync exit path
5102893 docs: report Task 1 of the media library and FFmpeg stage
62c6dfb build: resolve embedded FFmpeg/FFprobe paths
ea0ede8 docs: report Task 2 of the media library and FFmpeg stage
6205de6 feat: capture bounded standard output in ProcessRunner
a452c39 fix: name and document the stdout cap as characters, not bytes
f069d94 docs: report the ProcessRunner stdout capture extension (post Task 1)
1d12799 feat: parse FFprobe output for media validation
99442ec docs: report Task 3 of the media library and FFmpeg stage
63eaf00 feat: add media and FFmpeg job persistence
67c7f02 docs: report Task 4 of the media library and FFmpeg stage
5c408ed feat: import media without touching the original file
58ae8ea docs: report Task 5 of the media library and FFmpeg stage
179a992 fix: clean up ReadOnly temp files after a failed import
50d4859 feat: process the normalization queue while no output is active
e478230 docs: report Task 6 of the media library and FFmpeg stage
bda4d53 docs: update the Task 5 report with the ReadOnly cleanup fix section
f657692 fix: keep the normalization queue loop alive after a job processing failure
0af5336 docs: report the normalization queue loop-resilience fix (post Task 6)
d6984ad fix: back off after a swallowed job-processing exception instead of spinning
840b978 fix: delete temp files before marking a job's terminal state
199601e docs: report the temp-cleanup ordering fix and the SqliteConnection concurrency finding
fea52b9 fix: lock LibraryDatabase.Connection access for thread-safety
0398aba docs: report the LibraryDatabase.Connection thread-safety fix
bf294fa feat: recover interrupted media jobs on startup
96ab979 docs: report Task 7 of the media library and FFmpeg stage
556feff fix: clean up ReadOnly temp files during startup recovery without crashing
81d1865 docs: report the startup ReadOnly cleanup fix (post Task 7)
9fb2806 feat: activate the media queue panel in MainWindow
388eb52 docs: report Task 8 of the media library and FFmpeg stage
ca9b308 fix: notify the media queue when an output window closes directly
f3170bf docs: report the missing notify call sites fix (post Task 8)
3e42110 test: add an opt-in check against the real FFmpeg binaries
cfe1c8c docs: report Task 9 of the media library and FFmpeg stage
7d4c845 fix: lock shared Connection access in queue test helpers
15f8097 docs: report the queue test-helper locking fix (post final review)
```

37 commits locales, ninguno pusheado. `git log --oneline -1` confirma `HEAD` en `15f8097`, rama `stage3-media-library`, sin tracking remoto configurado para esta rama.

## Reportes por task (en `.superpowers/sdd/`)

`task-13-report.md` (+ `task-13b-report.md`, extensión de `ProcessRunner`), `task-14-report.md`, `task-15-report.md`, `task-16-report.md`, `task-17-report.md`, `task-18-report.md` (+ `task-18c-report.md`, fix de concurrencia), `task-19-report.md`, `task-20-report.md`, `task-21-report.md`, `task-22-report.md` (fix post-revisión final).

## Concerns / pendientes que quedaron documentados (no bloqueantes para 3A, a considerar en 3B o en una revisión puntual futura)

- `MediaImporter.ImportAsync` crea la fila `media`/`ffmpeg_jobs` antes de mover el archivo a su ubicación final bajo `tmp\{mediaId}\`; una falla justo en esa ventana deja un job que fallará permanentemente al reiniciar (sin corromper nada ni dejar huérfanos, pero sin poder reintentarse porque `original_path` no se vuelve a leer). Anotado en la revisión final como Minor.
- Un crash exactamente entre `File.Move` del máster y `CompleteMasterJob` puede dejar un `master\{uuid}.mp4` sin referencia en la base. Acotado, consistente con el diseño (sección 6, paso 8), sin barrido de limpieza para ese caso en 3A.
- `MediaStatusLabel` en `MainWindow` no mapea el estado `optimizing` (correcto para 3A, ya que ningún medio llega a ese estado sin el job `variant_720p` de 3B) — anotado para no olvidarlo al implementar 3B.

## Confirmación final

```
git status --short   → (vacío)
git log -1 --oneline  → 15f8097 docs: report the queue test-helper locking fix (post final review)
```

Todos los commits de esta sesión son locales en la rama `stage3-media-library` del worktree `c:\Users\pmpel\projects\renuevo-presenter-stage3`. No se ejecutó ningún `git push`. El repositorio principal en `main` (`c:\Users\pmpel\projects\renuevo-presenter`) permanece intacto.
