# Task 13 report: `ProcessRunner` — ejecutar un proceso externo de forma segura y cancelable

(Task 1 del plan `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-queue.md` — numerado 13 en este repo, continuando `.superpowers/sdd/task-12-report.md`.)

## Status

Implementada la Task 1 del plan de biblioteca multimedia/cola FFmpeg: `Renuevo.Presenter.Ffmpeg.ProcessRunner`, la primitiva de bajo nivel que ejecuta un proceso externo con `ProcessStartInfo.ArgumentList`, captura stdout/stderr sin deadlock, y distingue cancelación externa (`OperationCanceledException`) de timeout interno (`TimeoutException`), matando el proceso (`Kill(entireProcessTree: true)`) en ambos casos.

## Archivos

- `src/Renuevo.Presenter/Ffmpeg/ProcessRunner.cs` (nuevo)
- `tests/Renuevo.Presenter.Tests/Ffmpeg/ProcessRunnerTests.cs` (nuevo)

## Desviación del guion de la task documentada en vivo: `timeout /t N` no sirve en este entorno

El brief sugería simular demoras controladas con `cmd.exe /c "timeout /t N"`. Al ejecutar RED 2 la primera vez, el test terminó en 170 ms en vez de colgarse/expirar — investigué con un script `Process` directo desde PowerShell y confirmé que `timeout.exe` sale inmediatamente con `ERROR: No es compatible la redirección de entradas...` en cuanto stdin del proceso no es una consola interactiva real (que es siempre el caso cuando `RedirectStandardOutput`/`RedirectStandardError` están activos y el proceso padre — el test host — tampoco tiene consola interactiva propia). Esto es un comportamiento documentado de `timeout.exe`, no un bug de `ProcessRunner`.

Reemplacé la demora simulada por `ping -n <N+1> 127.0.0.1 >nul` (utilidad estándar de Windows, invocada igual que `timeout` desde dentro del script de `cmd.exe /c`, sin comprometer un binario nuevo ni tocar FFmpeg/FFprobe reales — sigue siendo únicamente `cmd.exe` el proceso lanzado directamente por los tests). Verifiqué manualmente con `Process` que `ping -n 6 127.0.0.1 >nul` tarda ~5 s de forma estable con IO redirigida antes de usarlo en los tests. Con este cambio, RED 2 y RED 3 fallan genuinamente (colgados hasta el guard de test de 2 s) tal como pedía el enunciado.

## TDD — 3 pares RED/GREEN, en orden, sin combinar pasos

### Par 1 — `CapturesExitCodeAndStandardErrorTail`

**RED 1** — comando: `dotnet test --filter FullyQualifiedName~ProcessRunnerTests` (con sólo el archivo de test creado, sin `ProcessRunner.cs`).

Fallo real:
```
C:\...\ProcessRunnerTests.cs(1,25): error CS0234: El tipo o el nombre del espacio de nombres 'Ffmpeg' no existe en el espacio de nombres 'Renuevo.Presenter' (¿falta alguna referencia de ensamblado?)
```
El brief predecía `CS0246` (`ProcessRunner` no existe); el error real es `CS0234` porque falta el *namespace* completo `Renuevo.Presenter.Ffmpeg`, no sólo el tipo — mismo motivo de fondo ("no existe todavía nada de esto"), variación esperada frente a la predicción aproximada del brief.

**GREEN 1** — implementé `RunAsync` con `ProcessStartInfo { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, ArgumentList = arguments }`, dos tareas asíncronas separadas para drenar stdout (`ReadToEndAsync`) y stderr línea por línea a una `Queue<string>` acotada a las últimas 50 líneas (`StandardErrorTailLines`), esperando ambas con `Task.WhenAll` — nunca lectura secuencial bloqueante, evitando el deadlock de buffer lleno. `cancellationToken`/`timeout` aún no conectados en este paso (deliberado, para que RED 2 sea un fallo genuino, ver más abajo).

Comando: `dotnet test --filter FullyQualifiedName~ProcessRunnerTests`
```
Correctas! - Con error: 0, Superado: 1, Omitido: 0, Total: 1, Duración: 666 ms
```

### Par 2 — `CancelsProcessWhenTokenIsCancelled`

**RED 2** — agregué el test (cancela el token a los 200 ms sobre `cmd.exe /c "ping -n 31 127.0.0.1 >nul"` ~30 s; guard de test con `Task.WhenAny` contra `Task.Delay(2 s)`).

Primer intento (con `timeout /t 30`, antes de descubrir el problema de stdin): fallo espurio, `Assert.Throws() Failure: No exception was thrown` a los 170 ms — no era el fallo esperado, así que investigué (ver sección de desviación arriba) en vez de aceptarlo como el RED válido.

Tras cambiar a `ping -n 31 127.0.0.1 >nul`, RED 2 real:
```
[FAIL] CancelsProcessWhenTokenIsCancelled [2 s]
Mensaje de error:
 RunAsync did not return within the test guard window (00:00:02); elapsed 00:00:02.0017398.
```
Correcto: sin `Kill` conectado al token externo, `RunAsync` sigue esperando el proceso completo y el guard de 2 s del test expira primero — falla rápido y visible, no cuelga la suite.

**GREEN 2** — agregué `linkedCts.Token.Register(static state => TryKill((Process)state!), process)` y pasé el token a `process.WaitForExitAsync(linkedCts.Token)` (`TryKill` verifica `!process.HasExited` y llama `process.Kill(entireProcessTree: true)`, atrapando `InvalidOperationException` si el proceso ya salió en la carrera entre el chequeo y el kill).

Primera corrida tras implementar: `Assert.Throws() Failure: Exception type was not an exact match — Expected: OperationCanceledException, Actual: TaskCanceledException`. Corregí la aserción del test de `Assert.ThrowsAsync<OperationCanceledException>` a `Assert.ThrowsAnyAsync<OperationCanceledException>` (coincidencia por tipo asignable, no exacta) — `TaskCanceledException` **es** un `OperationCanceledException` (`Process.WaitForExitAsync(CancellationToken)` lanza ese subtipo internamente), que es exactamente lo que pide el diseño ("propagar `OperationCanceledException` del externo"), así que ésta era una aserción de test demasiado estricta, no un defecto de la implementación.

Comando: `dotnet test --filter FullyQualifiedName~ProcessRunnerTests`
```
Correctas! - Con error: 0, Superado: 2, Omitido: 0, Total: 2, Duración: 427 ms
```

### Par 3 — `ThrowsWhenTimeoutElapsesEvenWithoutExternalCancellation`

**RED 3** — agregué el test (`timeout: TimeSpan.FromMilliseconds(300)` sobre `cmd.exe /c "ping -n 11 127.0.0.1 >nul"` ~10 s, sin token externo).

Fallo real:
```
[FAIL] ThrowsWhenTimeoutElapsesEvenWithoutExternalCancellation [2 s]
Mensaje de error:
 Assert.Same() Failure: Values are not the same instance
Expected: Task<ProcessResult,...> { Status = WaitingForActivation }
Actual:   Task { Status = RanToCompletion }
```
Correcto: el parámetro `timeout` interno no estaba conectado a ninguna cancelación todavía, así que `RunAsync` sigue esperando el proceso de ~10 s y pierde contra el guard de 2 s del test (el `Task.Delay` gana el `WhenAny`).

**GREEN 3** — agregué `timeoutCts = new CancellationTokenSource(timeout)` y `linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token)`. `WaitForExitAsync(linkedCts.Token)` se envuelve en `try/catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)`: si el disparador fue el timer interno y el token externo *no* fue cancelado, se relanza como `TimeoutException`; en cualquier otro caso (token externo cancelado, con o sin timer disparado casi al mismo tiempo) la `OperationCanceledException`/`TaskCanceledException` original se propaga sin modificar — así se distingue de forma inequívoca cuál de los dos disparó, priorizando la cancelación externa cuando ambos coinciden.

Comando: `dotnet test --filter FullyQualifiedName~ProcessRunnerTests`
```
Correctas! - Con error: 0, Superado: 3, Omitido: 0, Total: 3, Duración: 800 ms
```

Repetí la suite focal 3 veces más para descartar flakiness por temporización: 914 ms, 799 ms, 804 ms — 3/3 estable en las cuatro corridas.

## Verificación completa (evidencia fresca de esta sesión)

```
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
OK .NET SDK 10.0.302
OK git version 2.54.0.windows.1
Entorno mínimo listo.

dotnet restore RenuevoPresenter.slnx --locked-mode
Se ha restaurado ...Tests.csproj (en 496 ms).
Se ha restaurado ...Renuevo.Presenter.csproj (en 496 ms).

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
Compilación correcta.
    0 Advertencia(s)
    0 Errores
Tiempo transcurrido 00:00:11.50

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
Correctas! - Con error: 0, Superado: 60, Omitido: 0, Total: 60, Duración: 1 s

git diff --check
(sin salida, exit 0)

git status --short
(limpio después del commit)
```

Suite completa: 57 tests previos (etapa 1 + Tasks 1–6 de la etapa de biblioteca de canciones) + 3 nuevos de `ProcessRunnerTests` = **60/60**.

Verifiqué además, tras las corridas de RED 2/RED 3 (donde el proceso hijo podía quedar corriendo antes de implementar el `Kill`), que no quedó ningún `cmd.exe`/`PING.EXE` huérfano una vez implementado GREEN 2/3: `Get-CimInstance Win32_Process -Filter "Name='cmd.exe' or Name='PING.EXE'"` sólo mostró dos `cmd.exe` preexistentes y no relacionados (native-messaging hosts de extensiones de Chrome, con `CommandLine` que lo confirma), y ningún `PING.EXE`.

## Self-review

- **Completitud**: los 3 pares RED/GREEN están implementados en el orden exacto del brief, cada uno con un fallo real confirmado antes de escribir la implementación correspondiente (documentado arriba, incluida la corrección de la aserción de test en GREEN 2 y el cambio de `timeout /t N` a `ping -n N` antes de un RED 2 válido).
- **Calidad**: drenado de stdout/stderr con dos tareas asíncronas independientes iniciadas antes de esperar la salida del proceso (nunca lectura secuencial) — evita el deadlock clásico de buffer lleno. `TryKill` usa `Process.Kill(entireProcessTree: true)` y protege la carrera con `!process.HasExited` + `catch (InvalidOperationException)`.
- **Disciplina**: superficie pública final es exactamente la del brief — `ProcessResult(int ExitCode, string StandardErrorTail)` (record sellado) y `ProcessRunner.RunAsync(...)` (clase estática). `TryKill`, `CreateProcess`, `DrainStandardErrorTailAsync` son privados. No se agregaron interfaces, DI, ni parámetros adicionales.
- **Testing**: los 3 tests invocan `cmd.exe` real (nunca FFmpeg/FFprobe), sin mocks; cada uno tiene un guard interno de 2 s (`Task.WhenAny` contra `Task.Delay`) para fallar rápido y visible si la cancelación/timeout no funcionara, en vez de colgar la suite. Build y test quedaron con 0 advertencias.

## Concerns / pendientes

- Ninguno bloqueante. Para tasks futuras que sí invoquen FFmpeg/FFprobe reales: si se necesita progreso incremental de stdout (no sólo el resultado final), `ProcessRunner` actual sólo expone `StandardErrorTail`; se agregará superficie nueva si una task futura lo requiere con necesidad demostrada, no antes (regla del repo).
- La sustitución de `timeout /t N` por `ping -n N 127.0.0.1 >nul` para simular demoras en tests quedó documentada en este reporte por si una task futura reutiliza el mismo patrón de "proceso fake pequeño" — `timeout.exe` no es fiable bajo IO redirigida en este entorno.

## Commit

Local únicamente, sin `push`:

```
0e70797 feat: run external processes safely with capture, cancellation, and timeout
 2 files changed, 161 insertions(+)
 create mode 100644 src/Renuevo.Presenter/Ffmpeg/ProcessRunner.cs
 create mode 100644 tests/Renuevo.Presenter.Tests/Ffmpeg/ProcessRunnerTests.cs
```

## Fix: drain-task race (post-review)

Finding de revisión (Important) sobre `RunAsync`: `stdoutDrainTask`/`stderrDrainTask` se iniciaban antes de `await process.WaitForExitAsync(...)`, y en el camino feliz se esperaban con `Task.WhenAll` antes de retornar — pero si `WaitForExitAsync` lanzaba (`TimeoutException` relanzada, o `OperationCanceledException` propagada por cancelación externa), el método salía sin esperar esas dos tareas. El `using var process = ...` disponía el `Process` al salir, tirando abajo `process.StandardOutput`/`StandardError` en carrera con las tareas de drenado todavía corriendo, que podían entonces recibir `ObjectDisposedException` en su lectura de stream — no fatal (no crash, no `ProcessResult` incorrecto, porque el tail se descarta igual en una corrida fallida), pero al ser fire-and-forget en ese camino, cualquier excepción quedaba sin observar.

### Cambio

En `src/Renuevo.Presenter/Ffmpeg/ProcessRunner.cs`:

- Envolví `await process.WaitForExitAsync(linkedCts.Token)` (incluido el `catch` que relanza `TimeoutException`) en un `try/finally`. El `finally` llama a un nuevo helper privado `AwaitDrainTasksIgnoringExceptionsAsync(stdoutDrainTask, stderrDrainTask)` que hace `await Task.WhenAll(...)` dentro de un `try/catch` vacío — así ambas tareas de drenado se esperan siempre (éxito, timeout interno, o cancelación externa) antes de que el `using var process` las dispose, y cualquier excepción de las tareas de drenado (p. ej. `ObjectDisposedException` por la carrera) se traga sin enmascarar la excepción real (`TimeoutException`/`OperationCanceledException`) que se esté propagando desde el bloque.
- Se quitó el `await Task.WhenAll(stdoutDrainTask, stderrDrainTask)` que estaba sólo en el camino feliz (antes del `return`), porque ahora el `finally` ya lo cubre en todos los caminos.
- Aplicado también el finding Minor (trivial, junto con el fix): `stdoutDrainTask` pasó de `process.StandardOutput.ReadToEndAsync()` (bufferizaba todo stdout en un `string` nunca usado) a `process.StandardOutput.BaseStream.CopyToAsync(Stream.Null)` — sigue evitando el deadlock de pipe lleno sin acumular memoria sin límite ante un proceso hijo con salida ruidosa (FFmpeg real).

Nota de comportamiento: con este cambio, una excepción de una tarea de drenado en el camino exitoso también queda tragada (antes, sin el `try/finally`, habría propagado y hecho fallar `RunAsync`). Es la forma pedida explícitamente por el finding ("both drain tasks are always awaited ... on every code path — not just the success path", con excepciones "safely swallowed/ignored"), y es consistente con que el tail buffer es best-effort.

### Verificación (evidencia fresca de esta sesión, en el worktree `renuevo-presenter-stage3`, branch `stage3-media-library`)

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
Compilación correcta.
    0 Advertencia(s)
    0 Errores
Tiempo transcurrido 00:00:12.35

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~ProcessRunnerTests
Correctas! - Con error:     0, Superado:     3, Omitido:     0, Total:     3, Duración: 722 ms

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
Correctas! - Con error:     0, Superado:    60, Omitido:     0, Total:    60, Duración: 814 ms

git diff --check
(sólo advertencia de normalización de fin de línea LF→CRLF, sin problemas reales de whitespace)

git status --short
(limpio después del commit)
```

Los 3 tests de `ProcessRunnerTests` (exit code + captura de stderr, cancelación externa, timeout interno) siguen pasando sin cambios en el archivo de test. Suite completa: 60/60, sin regresiones.

### Commit

Local únicamente, sin `push`:

```
bd9f441 fix: await drain tasks on every RunAsync exit path
 1 file changed, 24 insertions(+), 3 deletions(-)
```
