# Biblioteca multimedia y cola FFmpeg — plan 3A (importación, biblioteca y cola)

> **Para trabajadores agénticos:** SUB-SKILL OBLIGATORIA: usar `superpowers:executing-plans` para ejecutar este plan tarea por tarea. Aplicar `superpowers:test-driven-development` en cada cambio de comportamiento y `superpowers:verification-before-completion` antes de declarar terminada la etapa.

**Goal:** Importar un video, validarlo con FFprobe, normalizarlo a un máster H.264 mediante FFmpeg sólo cuando no hay proyección activa, persistir su estado en SQLite, recuperarse de un cierre inesperado, y mostrar la lista/estado en el bloque "Cola multimedia" ya reservado en `MainWindow`. Sin selector de reproducción nuevo ni perfiles todavía (eso es el plan 3B).

**Depende de:** `docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md` (aprobado el 2026-07-22).

**Architecture:** Namespaces nuevos `Renuevo.Presenter.Ffmpeg` (proceso externo, FFprobe, importación, cola) y clases nuevas en `Renuevo.Presenter.Library` (`MediaRecord`, `MediaJobRecord`, `MediaLibrary`), mismo patrón que `SongLibrary`/`PlaylistLibrary`/`BibleLibrary`. Sin interfaces, sin DI, sin ORM, sin bus de eventos genérico, sin sistema de jobs pluggable — dos tipos de job fijos (`master`, `variant_720p`; este plan sólo implementa `master`, `variant_720p` es 3B).

**Tech Stack:** C# 14, .NET 10, `Microsoft.Data.Sqlite` (ya presente), `System.Diagnostics.Process`, `System.Text.Json`, xUnit.

**Global Constraints:** No `git push`; no agregar dependencias de producción; `ProcessStartInfo.ArgumentList` siempre, nunca una cadena de shell; ningún proceso FFmpeg mientras haya una salida (pública o escenario) abierta — se cancela inmediatamente si se abre una durante un job; una falla sólo borra temporales administrados por la app, nunca el original externo; no se commitean binarios de FFmpeg al repositorio.

---

## Mapa de archivos

```text
src/Renuevo.Presenter/
├── Ffmpeg/
│   ├── ProcessRunner.cs
│   ├── FfmpegTools.cs
│   ├── MediaProbe.cs
│   ├── MediaImporter.cs
│   └── MediaNormalizationQueue.cs
├── Library/
│   ├── MediaRecord.cs
│   ├── MediaJobRecord.cs
│   └── MediaLibrary.cs
├── App.xaml.cs (modificar)
├── MainWindow.xaml (modificar)
└── MainWindow.xaml.cs (modificar)
tests/Renuevo.Presenter.Tests/
├── Ffmpeg/
│   ├── ProcessRunnerTests.cs
│   ├── MediaProbeTests.cs
│   ├── MediaImporterTests.cs
│   └── MediaNormalizationQueueTests.cs
├── Library/
│   └── MediaLibraryTests.cs
└── Import/fixtures/
    └── sample-probe-valid.json, sample-probe-no-audio.json, sample-probe-invalid.json
```

Ningún proyecto ni dependencia nueva: `tools/ffmpeg/ffmpeg.exe`/`ffprobe.exe` no se agregan en este plan (se documentan como requisito de despliegue posterior; los tests rápidos de este plan no los necesitan, ver Task 1 y Task 3).

## Task 1: ejecutar un proceso externo de forma segura y cancelable

**Archivos:** crear `Ffmpeg/ProcessRunner.cs`, `tests/Renuevo.Presenter.Tests/Ffmpeg/ProcessRunnerTests.cs`.

**Interfaz exacta:**

```csharp
namespace Renuevo.Presenter.Ffmpeg;

public sealed record ProcessResult(int ExitCode, string StandardErrorTail);

public static class ProcessRunner
{
    public static Task<ProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
```

Para no depender del FFmpeg real ni de un ejecutable fake nuevo a mantener, los tests de esta task invocan `cmd.exe` (siempre presente en Windows) con `ArgumentList = ["/c", "<script>"]` para simular comportamientos: salida estándar/error, código de salida distinto de cero, y demoras controladas con `timeout /t N`. Esto es el "proceso fake pequeño" que pide el diseño (sección 15), sin comprometer un binario nuevo.

- [ ] **RED 1:** `ProcessRunnerTests.CapturesExitCodeAndStandardErrorTail` — `cmd.exe /c "echo fallo 1>&2 & exit /b 3"`. Ejecutar `dotnet test --filter FullyQualifiedName~ProcessRunnerTests`. Fallo esperado: `CS0246` (`ProcessRunner` no existe).
- [ ] **GREEN 1:** Implementar `RunAsync` con `ProcessStartInfo { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, ArgumentList = arguments }`, leer stdout/stderr con tareas asíncronas separadas (evitar el deadlock de buffer lleno), conservar sólo las últimas 50 líneas de stderr. Verificar `ExitCode == 3` y que `StandardErrorTail` contiene `"fallo"`.
- [ ] **RED 2:** `CancelsProcessWhenTokenIsCancelled` — lanzar `cmd.exe /c "timeout /t 30"`, cancelar el token a los ~200 ms, medir que `RunAsync` retorna (o lanza `OperationCanceledException`) en menos de 2 segundos, no esperando los 30s completos. Ejecutar y confirmar fallo real (sin cancelación implementada, el test debe expirar/tardar los 30s o colgarse — usar un timeout de test corto para que falle rápido y visiblemente, no que cuelgue la suite).
- [ ] **GREEN 2:** Registrar `cancellationToken` para llamar `process.Kill(entireProcessTree: true)`.
- [ ] **RED 3:** `ThrowsWhenTimeoutElapsesEvenWithoutExternalCancellation` — `timeout` interno de `RunAsync` (parámetro `timeout`) menor a la duración del proceso (`cmd.exe /c "timeout /t 10"` con `timeout: TimeSpan.FromMilliseconds(300)`), confirmar que el proceso se mata y se lanza una excepción específica (`TimeoutException`) sin esperar los 10s.
- [ ] **GREEN 3:** Vincular un `CancellationTokenSource` interno al `timeout` recibido, además del `cancellationToken` externo; distinguir en el catch cuál disparó para lanzar `TimeoutException` vs propagar `OperationCanceledException` del externo.
- [ ] Suite completa + build Release + `git diff --check` + commit (`feat: run external processes safely with capture, cancellation, and timeout`).

## Task 2: resolver rutas de FFmpeg/FFprobe embebidos

**Archivos:** crear `Ffmpeg/FfmpegTools.cs`, sin test dedicado (dos constantes de ruta, sin comportamiento condicional que amerite TDD — se ejercita indirectamente en Task 3 vía `MediaProbe`).

```csharp
namespace Renuevo.Presenter.Ffmpeg;

public static class FfmpegTools
{
    public static string FfmpegPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg", "ffmpeg.exe");

    public static string FfprobePath { get; } =
        Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg", "ffprobe.exe");
}
```

No hay seam de configuración aquí (ver diseño, sección 3): el seam real es que `ProcessRunner.RunAsync` recibe la ruta del ejecutable como parámetro explícito, así que cualquier código que la use (Task 3+) puede pasar `FfmpegTools.FfprobePath` en producción y una ruta de `cmd.exe`/fixture en tests, sin que `FfmpegTools` necesite saberlo.

- [ ] Build Release limpio (no hay lógica nueva que testear aisladamente) + commit (`build: resolve embedded FFmpeg/FFprobe paths`).

## Task 3: interpretar la salida de FFprobe

**Archivos:** crear `Ffmpeg/MediaProbe.cs`, `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaProbeTests.cs`, fixtures `tests/Renuevo.Presenter.Tests/Import/fixtures/sample-probe-valid.json`, `sample-probe-no-audio.json`, `sample-probe-invalid.json` (JSON real de ejemplo con la forma que produce `ffprobe -print_format json -show_format -show_streams`, con streams `codec_type=video`/`audio` según corresponda; el "inválido" no tiene ningún stream `video`).

**Interfaz exacta:**

```csharp
namespace Renuevo.Presenter.Ffmpeg;

public sealed record MediaProbeResult(bool HasVideo, bool HasAudio, double DurationSeconds);

public static class MediaProbe
{
    public static MediaProbeResult ParseJson(string ffprobeJson);

    public static Task<MediaProbeResult> InspectAsync(
        string ffprobeExecutablePath,
        string mediaFilePath,
        CancellationToken cancellationToken = default);
}
```

`ParseJson` es pura y se prueba sin ningún proceso externo (sección 15 del diseño: "sin mocks del `Process`, sólo un seam de ruta"). `InspectAsync` recibe `ffprobeExecutablePath` explícito (no lee `FfmpegTools.FfprobePath` internamente) para que los tests puedan apuntarlo a un `cmd.exe` que imprima uno de los fixtures JSON por stdout, ejercitando la integración real con `ProcessRunner` sin invocar FFprobe real.

- [ ] **RED 1:** `MediaProbeTests.ParseJsonDetectsVideoAndAudioStreams` con `sample-probe-valid.json` → `HasVideo=true`, `HasAudio=true`, `DurationSeconds` igual al valor de `format.duration` del fixture. Ejecutar y confirmar `CS0246` (`MediaProbe` no existe).
- [ ] **GREEN 1:** Implementar `ParseJson` con `System.Text.Json`, recorriendo `streams[].codec_type` y leyendo `format.duration`.
- [ ] **RED 2:** `ParseJsonDetectsMissingAudio` con `sample-probe-no-audio.json` → `HasAudio=false`.
- [ ] **GREEN 2:** ya cubierto por la implementación del paso 1 si itera todos los streams sin asumir que el audio existe; confirmar que pasa sin cambios o ajustar si asumía audio presente.
- [ ] **RED 3:** `ParseJsonThrowsWhenNoVideoStreamExists` con `sample-probe-invalid.json` → excepción específica (`FormatException`) con mensaje claro ("no contiene un stream de video").
- [ ] **GREEN 3:** agregar el chequeo explícito y el `throw`.
- [ ] **RED 4:** `InspectAsyncParsesRealProcessOutput` — usar `cmd.exe` con `ArgumentList = ["/c", "type", "<ruta al fixture sample-probe-valid.json>"]` como `ffprobeExecutablePath`/argumentos simulados (o `["/c", $"type \"{fixturePath}\""]`), confirmar que `InspectAsync` delega a `ProcessRunner.RunAsync` y pasa el stdout capturado a `ParseJson`. Fallo esperado: `CS1061` (`InspectAsync` no existe todavía).
- [ ] **GREEN 4:** implementar `InspectAsync` invocando `ProcessRunner.RunAsync(ffprobeExecutablePath, [...argumentos reales de ffprobe...], timeout, cancellationToken)` y parseando el stdout con `ParseJson`. Nota: como el "ejecutable" en este test es `cmd.exe`, los argumentos reales de ffprobe (`-v error -print_format json ...`) no se usan en el test — el test verifica la integración `ProcessRunner → ParseJson`, no los argumentos exactos de ffprobe (esos se ejercitan en la prueba opcional con FFmpeg real, ver Task 9).
- [ ] Suite completa + commit (`feat: parse FFprobe output for media validation`).

## Task 4: esquema SQLite y CRUD de medios/trabajos

**Archivos:** modificar `Library/LibraryDatabase.cs` (agregar las dos tablas nuevas al DDL existente, sin tocar las tablas de la etapa 2); crear `Library/MediaRecord.cs`, `MediaJobRecord.cs`, `MediaLibrary.cs`, `tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs`.

**DDL a agregar** (sección 4 del diseño, texto idéntico):

```sql
CREATE TABLE IF NOT EXISTS media ( ... );
CREATE TABLE IF NOT EXISTS ffmpeg_jobs ( ... );
CREATE INDEX IF NOT EXISTS idx_ffmpeg_jobs_state ON ffmpeg_jobs(state);
```

**Interfaz exacta de `MediaLibrary`:**

```csharp
namespace Renuevo.Presenter.Library;

public sealed record MediaRecord(
    Guid Id, string OriginalPath, string? MasterPath, string? Variant720pPath,
    bool HasAudio, double? DurationSeconds, string Status, string? ErrorMessage,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? DeletedAt);

public sealed record MediaJobRecord(
    Guid Id, Guid MediaId, string Kind, string State, int Attempts,
    string? ErrorMessage, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed class MediaLibrary
{
    public MediaLibrary(LibraryDatabase database);

    public MediaRecord Create(string originalPath); // status=pending
    public MediaJobRecord EnqueueJob(Guid mediaId, string kind); // state=queued; kind="master" en esta task (variant_720p se agrega en 3B)
    public MediaJobRecord? NextQueuedJob(); // FIFO por created_at, o null si no hay ninguno
    public void MarkJobRunning(Guid jobId, Guid mediaId, string kind); // job=running; si kind="master", media.status pasa de pending a processing (variant_720p ya llega "optimizing" desde 3B, no se toca acá)
    public void CompleteMasterJob(Guid jobId, Guid mediaId, string masterPath, bool hasAudio, double durationSeconds); // job=done, media: master_path/has_audio/duration_seconds/status=ready
    public void FailJob(Guid jobId, Guid mediaId, string errorMessage); // job=failed, media.status=failed (asume kind=master en esta task; variant_720p es 3B)
    public void RequeueInterruptedJob(Guid jobId, Guid mediaId); // job vuelve a queued sin incrementar attempts, media vuelve a pending
    public IReadOnlyList<MediaRecord> List(); // excluye deleted_at
    public MediaRecord? Find(Guid id);
    public void ResetRunningJobsToQueued(); // recuperación de arranque: running -> queued, media processing -> pending
}
```

Nota explícita para evitar la ambigüedad que casi queda sin resolver: la sección 5 del diseño exige que `media.status` pase a `processing` cuando el job de máster empieza a correr (no sólo al terminar) — por eso `MarkJobRunning` recibe `mediaId`/`kind` y actualiza `media`, no sólo `ffmpeg_jobs`.

- [ ] **RED 1:** `MediaLibraryTests.CreateAssignsIdAndPendingStatus` — RED por `CS0246` (`MediaLibrary` no existe, ni las tablas). GREEN tras agregar el DDL a `LibraryDatabase` e implementar `Create`.
- [ ] **RED 2:** `EnqueueJobCreatesQueuedJobLinkedToMedia` — verificar `MediaId`/`Kind`/`State=queued`/`Attempts=0`.
- [ ] **RED 3:** `NextQueuedJobReturnsOldestByCreationOrder` — encolar dos jobs (de dos medios distintos) y confirmar que devuelve el más viejo primero; devuelve `null` si no hay ninguno en `queued`.
- [ ] **RED 4:** `MarkJobRunningUpdatesJobStateAndMediaStatus` — confirmar `State=running` vía SQL crudo contra `_database.Connection` (no hay `FindJob` público todavía, mismo patrón que `SongLibraryTests`/`PlaylistLibraryTests`) Y que `Find(mediaId)!.Status == "processing"` (transición `pending → processing` exigida por la sección 5 del diseño, no sólo un efecto de `CompleteMasterJob`).
- [ ] **RED 5:** `CompleteMasterJobUpdatesJobAndMedia` — tras `Create` + `EnqueueJob` + `MarkJobRunning`, llamar `CompleteMasterJob` y confirmar por `Find(mediaId)`: `Status=ready`, `MasterPath`, `HasAudio`, `DurationSeconds` correctos; el job queda `done` (verificar por SQL crudo).
- [ ] **RED 6:** `FailJobSetsErrorOnJobAndMedia` — `Status=failed`, `ErrorMessage` presente en `Find(mediaId)`.
- [ ] **RED 7:** `RequeueInterruptedJobResetsWithoutIncrementingAttempts` — job vuelve a `queued`, `Attempts` sigue en 0, `media.Status` vuelve a `pending`.
- [ ] **RED 8:** `ListExcludesDeletedMedia` y `ResetRunningJobsToQueuedRecoversFromCrash` (insertar un job `running` y un `media.status=processing` directamente por SQL, simulando un cierre inesperado; llamar `ResetRunningJobsToQueued`; confirmar que ambos vuelven a `queued`/`pending`).
- [ ] GREEN de cada uno con el SQL parametrizado mínimo (mismo estilo que `SongLibrary`/`PlaylistLibrary`, sin ORM).
- [ ] Suite completa + commit (`feat: add media and FFmpeg job persistence`).

## Task 5: importar un archivo sin tocar el original

**Archivos:** crear `Ffmpeg/MediaImporter.cs`, `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaImporterTests.cs`.

**Interfaz exacta:**

```csharp
namespace Renuevo.Presenter.Ffmpeg;

public static class MediaImporter
{
    public static async Task<MediaRecord> ImportAsync(
        MediaLibrary library,
        string sourcePath,
        string mediaRootDirectory, // .../media (para poder apuntar a un directorio temporal de test)
        string ffprobeExecutablePath,
        CancellationToken cancellationToken = default);
}
```

Reglas: copia `sourcePath` a `{mediaRootDirectory}\tmp\{uuid}\original.mp4` (nunca vuelve a abrir `sourcePath` después); valida tamaño máximo (2 GB, constante) ANTES de copiar; corre `MediaProbe.InspectAsync` sobre la copia; si inválido o sin video, borra `{mediaRootDirectory}\tmp\{uuid}\` completo y lanza (no crea fila en `media`); si válido, `library.Create(sourcePath)` + `library.EnqueueJob(mediaId, "master")`, y dispone del directorio temporal (queda para que `MediaNormalizationQueue`, Task 6, lo retome — o se documenta explícitamente si esta task deja el temporal listo para que la cola lo use directamente, evitando copiar dos veces).

- [ ] **RED 1:** `ImportAsyncRejectsFilesOverSizeLimit` — un archivo (o un `FileStream` simulando longitud vía `SetLength`, sin escribir 2GB reales a disco) que supera el límite → excepción específica, sin copiar nada, sin fila en `media`.
- [ ] **GREEN 1:** chequeo de `FileInfo.Length` antes de copiar.
- [ ] **RED 2:** `ImportAsyncRejectsInvalidMediaAndCleansUpTemp` — un archivo de texto plano renombrado `.mp4` (sin stream de video real) como `sourcePath`; usar un `ffprobeExecutablePath` de prueba (`cmd.exe` imprimiendo `sample-probe-invalid.json`, mismo patrón que Task 3) → excepción, `{mediaRootDirectory}\tmp\` queda vacío después (sin carpetas huérfanas), y `library.List()` no contiene ninguna fila nueva.
- [ ] **GREEN 2:** implementar la validación + limpieza en el `catch`.
- [ ] **RED 3:** `ImportAsyncCreatesPendingMediaAndQueuedJobOnSuccess` — `ffprobeExecutablePath` de prueba imprimiendo `sample-probe-valid.json` → `MediaRecord.Status == "pending"`, y un job `queued` de `kind="master"` asociado (verificar con `library.NextQueuedJob()`).
- [ ] **GREEN 3:** implementar el camino exitoso completo.
- [ ] **RED 4:** `ImportAsyncNeverReopensOrModifiesTheOriginalFile` — crear `sourcePath` con contenido conocido, importar, y después de que `ImportAsync` termine (éxito o falla), verificar que el contenido y la fecha de último acceso/escritura de `sourcePath` no cambiaron (o al menos que el archivo sigue existiendo con el mismo contenido — comparar hash antes/después).
- [ ] **GREEN 4:** confirmar que ninguna ruta del código abre `sourcePath` en modo escritura (debería ya cumplirse por construcción si sólo se usa `File.Copy` de lectura; este test es de regresión, no debería requerir cambios si Task 5 se implementó bien desde el paso 1).
- [ ] Suite completa + commit (`feat: import media without touching the original file`).

## Task 6: cola de normalización que respeta la proyección activa

**Archivos:** crear `Ffmpeg/MediaNormalizationQueue.cs`, `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs`.

**Interfaz exacta:**

```csharp
namespace Renuevo.Presenter.Ffmpeg;

public sealed class MediaNormalizationQueue
{
    public MediaNormalizationQueue(
        MediaLibrary library,
        string mediaRootDirectory,
        string ffmpegExecutablePath,
        string ffprobeExecutablePath);

    public void NotifyOutputsChanged(bool anyOutputOpen);
}
```

Comportamiento: mientras `anyOutputOpen == false`, toma `library.NextQueuedJob()` en un loop asíncrono (uno a la vez, nunca en paralelo), lo marca `running`, corre FFmpeg (argumentos de la sección 8 del diseño) sobre `{mediaRootDirectory}\tmp\{mediaId}\original.mp4` → `{mediaRootDirectory}\tmp\{mediaId}\master.mp4`, valida el resultado con `MediaProbe`, mueve atómicamente a `{mediaRootDirectory}\master\{mediaId}.mp4` con `File.Move`, llama `library.CompleteMasterJob(...)`, borra `{mediaRootDirectory}\tmp\{mediaId}\`. Si `anyOutputOpen` pasa a `true` mientras un job corre, cancela ese proceso inmediatamente, borra el temporal parcial, llama `library.RequeueInterruptedJob(...)`, y no toma ningún job nuevo hasta que vuelva a `false`.

- [ ] **RED 1:** `DoesNotStartAnyJobWhileAnOutputIsOpen` — encolar un job, llamar `NotifyOutputsChanged(true)`, esperar un intervalo corto, confirmar que el job sigue `queued` (no `running`) y que no se creó ningún archivo bajo `tmp\`.
- [ ] **GREEN 1:** el loop sólo arranca/continúa cuando el flag interno de "hay salida abierta" es `false`.
- [ ] **RED 2:** `ProcessesQueuedJobWhenNoOutputIsOpen` — con `ffmpegExecutablePath` de prueba (`cmd.exe` copiando el archivo de entrada al de salida con `copy`, simulando una "normalización" exitosa sin FFmpeg real) y `ffprobeExecutablePath` de prueba (imprime `sample-probe-valid.json`), llamar `NotifyOutputsChanged(false)`, esperar a que el job termine, confirmar `media.Status == "ready"`, `MasterPath` apunta a un archivo real bajo `master\`, y `tmp\{mediaId}\` ya no existe.
- [ ] **GREEN 2:** implementar el camino exitoso completo (ejecutar, probar, mover, completar, limpiar).
- [ ] **RED 3:** `CancelsRunningJobImmediatelyWhenAnOutputOpens` — usar un `ffmpegExecutablePath` de prueba que tarde (p. ej. `cmd.exe /c timeout /t 10`), llamar `NotifyOutputsChanged(false)` para que arranque, esperar a que quede `running` (con un pequeño polling), llamar `NotifyOutputsChanged(true)`, y confirmar en menos de ~2 segundos que: el proceso ya no está corriendo, el job volvió a `queued` con `Attempts` sin incrementar, `media.Status` volvió a `pending`, y `tmp\{mediaId}\` fue borrado.
- [ ] **GREEN 3:** cancelar el `CancellationTokenSource` del job en curso al recibir `NotifyOutputsChanged(true)`, y en el `catch (OperationCanceledException)` de ese job, requeue + limpieza en vez de marcarlo fallido.
- [ ] **RED 4:** `MarksJobFailedWhenFfmpegExitsWithError` — `ffmpegExecutablePath` de prueba con `cmd.exe /c exit /b 1`, confirmar `media.Status == "failed"` con `ErrorMessage` no vacío, y `tmp\{mediaId}\` borrado.
- [ ] **GREEN 4:** manejar `ExitCode != 0` de `ProcessRunner` como fallo, con `FailJob`.
- [ ] Suite completa + commit (`feat: process the normalization queue while no output is active`).

## Task 7: recuperación al iniciar la aplicación

**Archivos:** modificar `App.xaml.cs`.

- [ ] Prueba manual (no hay UI todavía que lo ejercite automáticamente de punta a punta; el comportamiento de `MediaLibrary.ResetRunningJobsToQueued` ya tiene test en Task 4): en `App.OnStartup`, después de abrir `LibraryDatabase`, llamar `MediaLibrary.ResetRunningJobsToQueued()` y borrar recursivamente `{mediaRootDirectory}\tmp\` si existe, antes de construir `MediaNormalizationQueue`.
- [ ] Exponer `App.MediaLibrary`/`App.MediaNormalizationQueue` como propiedades, mismo patrón que `SongLibrary`/`PlaylistLibrary`/`BibleLibrary`.
- [ ] Build Release limpio + suite completa (sin regresiones) + commit (`feat: recover interrupted media jobs on startup`).

## Task 8: activar el bloque "Cola multimedia" en MainWindow

**Archivos:** modificar `MainWindow.xaml`, `MainWindow.xaml.cs`.

Alcance explícito de esta task (3A): sólo lista + botón de importar + notificación a la cola. **No** se toca "Elegir MP4…" ni la reproducción todavía (eso es el plan 3B) — ambos botones conviven en esta task.

- [ ] Reemplazar el `TextBlock` estático "Cola multimedia (etapa 3)" por un `ListBox` (`MediaListBox`) que muestra `OriginalPath`/nombre de archivo y `Status` de cada `MediaRecord` de `_mediaLibrary.List()`, con una columna/plantilla que muestre `ErrorMessage` cuando `Status == "failed"` y un botón "Reintentar" visible sólo en ese estado (llama `_mediaLibrary.EnqueueJob(id, "master")` de nuevo).
- [ ] Agregar botón "Importar medio…" (`OnImportMedia`) que abre un `OpenFileDialog` filtrado a `*.mp4` y llama `MediaImporter.ImportAsync(...)`, refresca `MediaListBox` al terminar (éxito o error, mostrando el error en un `MessageBox` si falla el import mismo, no un job).
- [ ] Llamar `App.MediaNormalizationQueue.NotifyOutputsChanged(...)` en los mismos puntos donde `MainWindow` ya actualiza `_publicOutput`/`_stageOutput` (`OpenPublicOutput`/`OpenStageOutput`/`ClosePublicOutput`/`CloseStageOutput`/`RefreshDisplays`), calculando `anyOutputOpen = _publicOutput is not null || _stageOutput is not null`.
- [ ] Prueba manual: `dotnet run`, importar un MP4 real con las salidas cerradas, confirmar que aparece "Pendiente" y pasa a "Listo"; abrir una salida mientras un job corre (con un archivo lo bastante grande para alcanzar a verlo "Procesando") y confirmar que vuelve a "Pendiente" sin dejar nada corrupto.
- [ ] Suite completa + build Release + commit (`feat: activate the media queue panel in MainWindow`).

## Task 9: prueba opcional con FFmpeg real (no obligatoria para cerrar 3A)

**Archivos:** crear `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaProbeRealFfmpegTests.cs` marcado con `[Trait("Category", "RequiresRealFfmpeg")]`, excluido de la corrida por defecto (`dotnet test --filter "Category!=RequiresRealFfmpeg"` en CI/verificación estándar).

- [ ] Documentar en el mismo archivo de test cómo obtener los binarios reales de FFmpeg/FFprobe localmente (no se commitean) para correr esta prueba puntual.
- [ ] Un test que invoque `MediaProbe.InspectAsync` contra el `ffprobe.exe` real y un video fixture pequeño real, confirmando que los argumentos exactos de la sección 8 del diseño (`-v error -print_format json -show_format -show_streams`) producen un JSON parseable con el resultado esperado.
- [ ] No bloquea el cierre de 3A si no se ejecuta en esta sesión (los binarios no están garantizados en todos los entornos) — documentarlo así en el reporte de esta task.

## Revisión independiente después de cada tarea

Después de cada task (1 a 9), antes de continuar con la siguiente:

- [ ] Confirmar RED real (mensaje de error esperado, no un "no compila" genérico) y GREEN real con el comando de test focal.
- [ ] Confirmar que `ProcessStartInfo.ArgumentList` se usa en todo lugar que invoque un proceso externo — ninguna cadena interpolada como comando.
- [ ] Confirmar que ningún test de la suite rápida invoca el FFmpeg/FFprobe real (sólo `cmd.exe` u otros ejecutables ya presentes en Windows).
- [ ] Confirmar que una falla simulada no deja archivos huérfanos bajo `tmp\` en los tests que lo ejercitan.
- [ ] Build Release + suite completa + `git diff --check` + `git status --short` con resultado exacto pegado en el reporte de la task.
- [ ] Commit local, sin `push`.

## Pruebas manuales y gate físico

La prueba manual de Task 8 (importar, procesar, cancelar por apertura de salida) es funcional, en cualquier PC Windows con el SDK — no requiere el N3060. Ninguna task de este plan requiere la prueba física para completarse: el gate N3060 (sección 16 del diseño) se aplica recién cuando 3B esté implementada y haya un perfil real que medir en el equipo mínimo. No declarar 3A "lista para uso en vivo" — sólo "implementada y verificada por build/test/manual en un equipo de desarrollo".

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que la especificación (`2026-07-22-media-library-and-ffmpeg-design.md`) está aprobada.
- [ ] Confirmar que ningún test de la suite rápida requiere los binarios reales de FFmpeg/FFprobe.
- [ ] Confirmar que `MediaNormalizationQueue` nunca ejecuta dos jobs en paralelo.
- [ ] Confirmar que abrir una salida durante un job en curso lo cancela y limpia, sin excepción, en todos los tests que lo ejercitan.
- [ ] Confirmar que el original externo del operador nunca se abre en modo escritura ni se borra.
- [ ] Confirmar que todos los commits son locales y no hay `push`.
