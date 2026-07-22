# Task 18 report (brief: Task 6 "cola de normalización que respeta la proyección activa")

## Status

Implementado: `Ffmpeg/MediaNormalizationQueue.cs` + `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs`, interfaz exacta del brief (`MediaNormalizationQueue(MediaLibrary, string mediaRootDirectory, string ffmpegExecutablePath, string ffprobeExecutablePath)` + `void NotifyOutputsChanged(bool anyOutputOpen)`), sin dependencias nuevas, sin WPF/Dispatcher. Los 4 pares RED/GREEN del brief más el caso defensivo del gap de Task 5 están implementados y probados; se agregó además un test de "no pierde ni corre en paralelo jobs" como verificación explícita de la restricción de concurrencia.

## Diseño de concurrencia (resumen para el revisor)

- `_anyOutputOpen` arranca en `true` (conservador por diseño): hasta que `NotifyOutputsChanged` se llame explícitamente, la cola nunca arranca FFmpeg. Esto evita una carrera de arranque donde el loop en background podría tomar un job recién encolado antes de que el caller (test o `MainWindow`) reporte el estado real de las salidas. `MainWindow` (Task 8, futura) reporta el estado real (cerrado) en su propio refresh de displays, en los mismos puntos donde ya actualiza `_publicOutput`/`_stageOutput`.
- Un solo loop asíncrono (`RunLoopAsync`, iniciado en el constructor vía `Task.Run`) hace polling cada 50 ms cuando está inactivo (sin salida cerrada, o sin job) y encadena jobs sin pausa mientras haya trabajo — nunca dos jobs en paralelo porque el loop `await`ea `ProcessJobAsync` completo antes de pedir el siguiente.
- `_currentJobCts` (el `CancellationTokenSource` del job en curso) se guarda bajo `_lock` antes de arrancar FFmpeg. `NotifyOutputsChanged(true)` toma ese CTS bajo el mismo lock y lo cancela **fuera** del lock (para no bloquear/reentrar mientras `ProcessRunner`'s registro de cancelación mata el proceso de forma síncrona).
- Un job recién sacado de la cola vuelve a comprobar `_anyOutputOpen` bajo el lock antes de marcarlo `running`: si una salida se abrió en la ventana entre `NextQueuedJob()` y el chequeo, el job queda `queued` intacto, sin tocarlo.

## Bug real encontrado y corregido durante la implementación (no en el brief)

Durante GREEN 3 descubrí, con evidencia empírica repetible, que `ProcessRunner.RunAsync` puede **retornar normalmente** (no lanzar `OperationCanceledException`) con un `ExitCode` sin sentido cuando el proceso es matado por nuestro propio callback de cancelación (`Process.Kill(entireProcessTree: true)` registrado en `linkedCts.Token`) casi al mismo tiempo que `Process.WaitForExitAsync` completa por salida normal del proceso — una carrera benigna entre la ruta "el proceso salió" y la ruta "se pidió cancelación" dentro de `WaitForExitAsync`. Mi `catch (OperationCanceledException)` original nunca se disparaba en ese caso, y el código caía al chequeo normal `ExitCode != 0`, marcando el job `failed` en vez de `queued` (interrumpido). Diagnostiqué esto con logging temporal (no incluido en el commit final) que confirmó `FINISHED RunAsync ... exitCode=-1` sin excepción, justo después de que `NotifyOutputsChanged(true)` capturara y cancelara el CTS correcto.

**Corrección:** después de cada `await` que usa `jobCts.Token` (el `RunAsync` de FFmpeg y el `InspectAsync` de FFprobe), se comprueba explícitamente `jobCts.IsCancellationRequested` y, si es verdadero, se trata como preempción (requeue + limpieza) **sin mirar el resultado/exit code**, sea que la excepción se haya lanzado o no. El `catch (OperationCanceledException) when (jobCts.IsCancellationRequested)` se mantiene como red de seguridad para cuando sí se lanza.

## TDD — evidencia RED/GREEN

### RED 0 (compilación): la clase no existía

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
Falló con `CS0246: El nombre del tipo o del espacio de nombres 'MediaNormalizationQueue' no se encontró` (6 apariciones, una por test) hasta escribir `MediaNormalizationQueue.cs`.

### GREEN 1 — `DoesNotStartAnyJobWhileAnOutputIsOpen`

Encola un job (sin crear el `original.mp4`, para que si el bug existiera se notaría también un intento de acceso a archivo), llama `NotifyOutputsChanged(true)`, espera 400 ms, confirma `state == "queued"` y que `tmp\{mediaId}\` no existe. Pasa por el default conservador `_anyOutputOpen = true` + el chequeo explícito.

### GREEN 2 — `ProcessesQueuedJobWhenNoOutputIsOpen`

`ffmpegExecutablePath` = stub `.cmd` que ignora sus argumentos y hace `copy original.mp4 → master.mp4` (simula la normalización sin FFmpeg real); `ffprobeExecutablePath` = stub que imprime `sample-probe-valid.json` (fixture ya existente de Task 5). Llama `NotifyOutputsChanged(false)`, espera `ffmpeg_jobs.state == "done"`, confirma `media.status == "ready"`, `master_path` apunta a un archivo real bajo `master\{mediaId}.mp4`, y `tmp\{mediaId}\` fue borrado.

### GREEN 3 — `CancelsRunningJobImmediatelyWhenAnOutputOpens`

`ffmpegExecutablePath` = stub `.cmd` con `ping -n 31 127.0.0.1 >nul` (mismo patrón que `ProcessRunnerTests.CancelsProcessWhenTokenIsCancelled`, evita `timeout` que falla sin consola real). Arranca el job, espera `state == "running"` (polling), llama `NotifyOutputsChanged(true)`, mide el tiempo hasta `state == "queued"`. Encontró y forzó la corrección del bug de la carrera descrito arriba — sin la corrección, el test fallaba consistentemente (5/5 intentos) por timeout de 5 s esperando `"queued"`, porque el job quedaba `"failed"` en su lugar. Con la corrección: cancelación confirmada en bien menos de 2 s (típicamente <100 ms), `attempts == 0`, `media.status == "pending"`, `tmp\{mediaId}\` borrado.

### GREEN 4 — `MarksJobFailedWhenFfmpegExitsWithError`

`ffmpegExecutablePath` = stub `.cmd` con `exit /b 1`. Confirma `media.status == "failed"` con `error_message` no vacío y `tmp\{mediaId}\` borrado.

### GREEN defensivo — `FailsJobCleanlyWhenExpectedInputFileIsMissing`

Encola un job sin crear `tmp\{mediaId}\original.mp4` (simula el gap de Task 5: fila en DB sin archivo en disco). Confirma que la cola no cuelga ni crashea: `media.status == "failed"` con mensaje claro, `tmp\{mediaId}\` (que nunca llegó a existir) sigue sin existir.

### Extra — `ProcessesNextJobAfterAPreviousJobEvenWhenAnotherWasSkippedWhileOutputOpen`

Encola dos jobs con la salida abierta (ambos quedan `queued`, ninguno se toca), cierra la salida y confirma que ambos terminan `done`/`ready`, uno después del otro (nunca en paralelo, ninguno se pierde).

## Verificación fresca (esta sesión)

```
dotnet restore RenuevoPresenter.slnx --locked-mode
  → Restaurado sin cambios.

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 86, Omitido: 0, Total: 86.
```

Repetido 4 veces adicionales seguidas (sin recompilar) para descartar flakiness en los tests de concurrencia: 86/86 correctas las 4 veces (7/7 corridas totales en esta sesión, contando la de arriba).

```
git diff --check
  → Solo advertencia de fin de línea LF→CRLF preexistente en .superpowers/sdd/task-17-report.md (archivo no tocado por esta tarea; .superpowers/ está gitignored y el controlador lo maneja aparte). Exit code 0.

git status --short (antes del commit)
  →  M .superpowers/sdd/task-17-report.md   (preexistente, no tocado por mí, no incluido en el commit)
     ?? src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs
     ?? tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs
```

## Archivos modificados/creados

- `src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs` (nuevo, 321 líneas)
- `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs` (nuevo, 302 líneas, 6 tests)

No se modificó `ProcessRunner.cs`, `MediaProbe.cs`, `MediaLibrary.cs` ni `MediaImporter.cs` (se respetó "leerlos, no tocarlos" del brief). El fix del race de cancelación se hizo enteramente dentro de `MediaNormalizationQueue` (chequeo explícito de `jobCts.IsCancellationRequested` después de cada `await`, sin cambiar `ProcessRunner`), porque tratar "cancelación solicitada" como autoritativa sobre el resultado del proceso es responsabilidad correcta del llamador que sabe *por qué* canceló, no de `ProcessRunner` (que es un wrapper genérico de proceso, no sabe de "preempción vs. fallo real").

## Auto-revisión

- **Completitud:** los 4 pares RED/GREEN del brief + el caso defensivo + un test adicional de "no pierde ni paraleliza jobs" — todos verdes.
- **Corrección de concurrencia:** nunca dos jobs corren en paralelo (el loop `await`ea cada `ProcessJobAsync` antes de pedir el siguiente); cancelación al recibir `NotifyOutputsChanged(true)` confirmada en <2 s (típicamente <100 ms) incluso considerando el bug de carrera encontrado y corregido; ningún job se pierde ni se duplica (test adicional).
- **Calidad:** rutas exactas según diseño (`{mediaRootDirectory}\master\{mediaId}.mp4`, `{mediaRootDirectory}\tmp\{mediaId}\`), argumentos de FFmpeg exactamente los de la sección 8 del diseño (incluyendo el escape `\,` literal dentro del filtro `scale=...min(...)`), timeout de 15 minutos, `ProcessStartInfo.ArgumentList` vía `ProcessRunner` (nunca una cadena de shell).
- **Disciplina:** cero referencias a WPF/`Dispatcher`; única dependencia externa es `MediaLibrary`/`ProcessRunner`/`MediaProbe` ya existentes; se agregó `IDisposable` (no pedido explícitamente por el brief, pero necesario para: (a) que `App.OnExit`, sección 9 del diseño — "se cancela cualquier job en curso... antes de salir" — tenga un hook natural en una tarea futura, y (b) que los tests puedan detener limpiamente el loop en background antes de disponer la conexión SQLite compartida, evitando fugas de hilos entre tests). No se agregaron interfaces, DI, ni frameworks.
- **Testing:** todos los fakes de FFmpeg/FFprobe son `.cmd` reales lanzados por `cmd.exe` (mismo patrón que `MediaImporterTests`/`MediaProbeTests`/`ProcessRunnerTests`), nunca FFmpeg/FFprobe reales ni mocks de `Process`.

## Concerns

1. **Carrera de SQLite entre hilos:** esta es la primera tarea que introduce acceso concurrente real a la misma `SqliteConnection` (hilo de UI/test + loop en background). Verifiqué empíricamente con un test aislado descartado (no incluido en el commit) que lecturas y escrituras cruzadas entre hilos sobre la misma conexión funcionan correctamente (SQLite en modo serializado), pero no hay ningún lock explícito alrededor de `MediaLibrary`/`LibraryDatabase.Connection` — es el mismo patrón sin locking que ya tenían `MediaLibrary`/`LibraryDatabase` antes de esta tarea. Si Task 8 (UI) empieza a leer la biblioteca desde el hilo de WPF mientras la cola corre en background, vale la pena una revisión puntual de ese patrón en algún momento, aunque no encontré evidencia de que cause corrupción — sólo confirmé el bug de carrera de cancelación descrito arriba, que es independiente de SQLite.
2. **Salida silenciosa del loop ante fallo de `NextQueuedJob()`:** si `_library.NextQueuedJob()` lanza una excepción no relacionada con el cierre de la conexión (ej. un error transitorio real de SQLite), el loop hoy simplemente termina en silencio en vez de reintentar. Es la elección más simple y suficiente para esta tarea (evita que un test con la DB ya dispuesta deje un hilo compitiendo para siempre), pero en producción significaría que la cola deja de procesar jobs sin ningún aviso visible. No hay logging framework en el proyecto (prohibido por CLAUDE.md) ni un mecanismo de alerta al operador definido en el diseño para este caso puntual; queda fuera del alcance de esta tarea, pero anoto la limitación.
3. **`Dispose()` no está en la interfaz exacta del brief.** Lo agregué porque el diseño (sección 9) exige "se cancela cualquier job en curso... antes de salir" en `App.OnExit`, y sin él los tests no tenían forma limpia de detener el loop en background antes de cerrar la conexión SQLite compartida (usado en el `Dispose()` de los tests, ver `_queues` en `MediaNormalizationQueueTests`). Es aditivo — no cambia `NotifyOutputsChanged` ni el constructor — y una tarea futura (Task 7/8) puede llamarlo desde `App.OnExit` sin cambios adicionales aquí.

## Commit

Local únicamente, sin `git push`:

```
50d4859 feat: process the normalization queue while no output is active
```

`git status --short` después del commit: sólo queda `.superpowers/sdd/task-17-report.md` modificado (preexistente, no tocado por esta tarea) más este reporte sin trackear — ambos gitignored/manejados por el controlador, no por mí.

## Fix: loop resilience to job-processing failures (post-review)

### Finding

Reviewer (Important): `RunLoopAsync` wrapped only `NextQueuedJob()` in try/catch; `await ProcessJobAsync(job, …)` was unguarded. Inside `ProcessJobAsync`'s generic `catch (Exception ex)`, `FailAndCleanUp` calls `_library.FailJob(...)`, itself a DB write. If that write throws (e.g. transient SQLite contention now that a later task shares the connection between the background loop and the WPF UI thread), the exception escapes `ProcessJobAsync`, escapes `RunLoopAsync`, faults the background loop `Task`, and the queue silently stops processing all future jobs for the lifetime of the process — the opposite of design section 5's "cero jobs mientras alguna salida está activa... de forma literal, no aproximada" (a permanently dead loop cannot process zero *or* any jobs correctly, ever again).

### Deterministic failure trigger used (and why the lock-contention approach was avoided)

The prior interrupted attempt tried to force `MarkJobRunning`/`FailJob` to throw via real cross-connection SQLite write-lock contention (`BEGIN IMMEDIATE` + short `busy_timeout` on a second raw connection). That test passed unexpectedly even against the unfixed code, i.e. it never actually forced the throw — most likely because `LibraryDatabase` opens its connection with `PRAGMA journal_mode=WAL;`, and WAL mode allows a writer and readers to proceed concurrently without the same exclusive-lock blocking behavior rollback-journal mode has; a second connection's `BEGIN IMMEDIATE` does not reliably block/timeout a first connection's ordinary `UPDATE` the way it would under the default journal mode. Rather than fight WAL's concurrency semantics for a flaky timing-dependent repro, I used a still-fully-real, deterministic SQLite mechanism: a `TRIGGER` on `ffmpeg_jobs`, scoped to one specific job id, that does `RAISE(ABORT, 'test-forced-db-failure')` whenever that row's `state` is set to `'failed'`:

```sql
CREATE TRIGGER force_fail_job_error_{jobId:N}
BEFORE UPDATE OF state ON ffmpeg_jobs
WHEN NEW.id = '{jobId}' AND NEW.state = 'failed'
BEGIN
    SELECT RAISE(ABORT, 'test-forced-db-failure');
END;
```

This makes `MediaLibrary.FailJob(jobId, ...)` throw a genuine `Microsoft.Data.Sqlite.SqliteException` — no mocking, no timing dependency, no flakiness — exactly at the point the finding is about, and only for the targeted job, leaving a second job's `FailJob` call unaffected so it can serve as the "did the loop survive?" signal.

### Test added

`MediaNormalizationQueueTests.KeepsProcessingSubsequentJobsAfterAJobsFailureHandlingItselfThrows`: enqueues two master jobs (`jobA`, `jobB`) sharing one always-failing FFmpeg stub (`exit /b 1`, the existing `CreateFailingFfmpegStub` helper), installs the trigger above scoped to `jobA.Id`, starts the queue, and asserts `jobB` reaches `'failed'` within the usual 5 s guard.

- `jobA` processing: FFmpeg exits 1 → `FailAndCleanUp(jobA, ...)` → `_library.FailJob(jobA.Id, ...)` hits the trigger → throws. On unfixed code this is *not* inside a nested try, so it lands in `ProcessJobAsync`'s own `catch (Exception ex)`, which calls `FailAndCleanUp` a second time for the same job → `FailJob` throws again, this time *inside* the catch block itself, with nothing left to catch it → escapes `ProcessJobAsync` → escapes the unguarded `await` in `RunLoopAsync` → faults `_loopTask`.
- `jobB` never gets touched afterward on unfixed code (loop is dead), so it stays `'queued'` forever.

### RED (before the fix)

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~KeepsProcessingSubsequentJobsAfterAJobsFailureHandlingItselfThrows
```

Failed exactly as predicted, by timeout (not a crash/assert-mismatch — the loop task died silently, so `jobB` simply never left `'queued'`):

```
[FAIL] Renuevo.Presenter.Tests.Ffmpeg.MediaNormalizationQueueTests.KeepsProcessingSubsequentJobsAfterAJobsFailureHandlingItselfThrows [5 s]
  Mensaje de error:
   Condition was not met within 00:00:05.
  Seguimiento de la pila:
     at ...WaitUntilAsync(Func`1 condition, TimeSpan timeout) in MediaNormalizationQueueTests.cs:line 179
     at ...KeepsProcessingSubsequentJobsAfterAJobsFailureHandlingItselfThrows() in MediaNormalizationQueueTests.cs:line 346
```

### Fix

In `RunLoopAsync`, wrapped the `await ProcessJobAsync(job, shutdownToken);` call (previously bare) in:

```csharp
try
{
    await ProcessJobAsync(job, shutdownToken);
}
catch (Exception) when (!shutdownToken.IsCancellationRequested)
{
    // ... comment explaining the rationale (see source) ...
}
```

The `when (!shutdownToken.IsCancellationRequested)` guard is what distinguishes "a job's processing (or its own failure-handling) blew up unexpectedly — swallow and retry" from "we're in `Dispose()`'s intentional shutdown and an exception happened to come out of that same await" — in the latter case the exception is left to propagate and end the loop task, which is already the existing, tolerated shutdown path (`Dispose()`'s `_loopTask.Wait(...)` already wraps its wait in `catch (AggregateException)` and treats it as an unremarkable shutdown outcome). No logging framework was added, per project constraints; the reasoning lives entirely in a code comment.

### GREEN (after the fix)

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~MediaNormalizationQueueTests
  → Correctas! - Con error: 0, Superado: 7, Omitido: 0, Total: 7.
```

### Full suite (fresh, this session)

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 87, Omitido: 0, Total: 87.
```

(86 pre-existing + 1 new test = 87.)

```
git diff --check
  → warning: in the working copy of 'src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs', LF will be replaced by CRLF the next time Git touches it
  → exit code 0 (no actual whitespace-error lines, just the benign autocrlf notice)

git status --short (before commit)
  →  M src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs
     M tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs
```

### Files touched

- `src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs` — wrapped the `ProcessJobAsync` call in `RunLoopAsync` in a try/catch (13 lines added, 1 removed).
- `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs` — added `ForceFailJobToThrow` helper and the new test (53 lines added).

### Note on a related, out-of-scope observation

Concern #2 in this report's original "Concerns" section already flagged that `NextQueuedJob()`'s own catch unconditionally `return`s (stops the loop) on *any* exception, including a hypothetical transient one unrelated to DB disposal — that pre-existing behavior was explicitly out of scope for this finding (which was about the unguarded `ProcessJobAsync` call specifically) and was left untouched.

### Commit

Local only, no `git push`:

```
f657692 fix: keep the normalization queue loop alive after a job processing failure
```
