# Task 2 (stage 3B): la cola procesa ambos tipos de job

## Qué se implementó

`MediaNormalizationQueue.ProcessJobAsync` ahora rama por `job.Kind`:

- **`master`** (sin cambios de comportamiento): entrada `tmp\{mediaId}\original.mp4`, salida
  temporal `tmp\{mediaId}\master.mp4`, destino final `master\{mediaId}.mp4`, completa vía
  `MediaLibrary.CompleteMasterJob`.
- **`variant_720p`** (nuevo): entrada `media.MasterPath` (leído vía `_library.Find(job.MediaId)`,
  no hay `original.mp4` staged para un medio ya normalizado), la cola crea
  `tmp\{mediaId}\` ella misma (antes no existía para este tipo de job), salida temporal
  `tmp\{mediaId}\variant.mp4`, destino final `variant-720p\{mediaId}.mp4`, completa vía
  `MediaLibrary.CompleteVariantJob`. Mismo patrón temporal→probe→move atómico→limpieza que el
  máster.

Se agregó `BuildVariantArguments(masterPath, outputPath)` (mismo estilo/visibilidad que
`BuildMasterArguments`), según sección 8 del diseño (corrección post-3A): escala
`1280:720:force_original_aspect_ratio=decrease`, `-b:v 3M`.

`FailAndCleanUp`/`RequeueAndCleanUp` ahora pasan `job.Kind` (en vez del literal `"master"` que
dejó la Task 1) a `_library.FailJob`/`_library.RequeueInterruptedJob`, para que un job
`variant_720p` que falla o se cancela revierta `media.status` a `"ready"` (no `"pending"`, que
sería incorrecto porque el máster sigue siendo utilizable).

Se eliminó el filtro `job.Kind != "master"` en `RunLoopAsync` (quedó solo `if (job is null)`),
que antes dejaba cualquier `variant_720p` job encolado indefinidamente sin procesar.

## Evidencia TDD

### RED 1 — `ProcessesVariantJobUsingMasterAsSource` + `CancelsVariantJobImmediatelyWhenAnOutputOpens`

Se escribieron ambos tests contra el código sin modificar (con el filtro `job.Kind != "master"`
todavía en `RunLoopAsync`). Comando:

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter "FullyQualifiedName~MediaNormalizationQueueTests.ProcessesVariantJobUsingMasterAsSource|FullyQualifiedName~MediaNormalizationQueueTests.CancelsVariantJobImmediatelyWhenAnOutputOpens"
```

Resultado (falla por la razón esperada: el job `variant_720p` nunca sale de `queued` porque el
loop lo descarta):

```
[xUnit.net]     ...ProcessesVariantJobUsingMasterAsSource [FAIL]
  Mensaje de error: Condition was not met within 00:00:05.
     at WaitUntilAsync(...) line 223
     at ProcessesVariantJobUsingMasterAsSource() line 273
[xUnit.net]     ...CancelsVariantJobImmediatelyWhenAnOutputOpens [FAIL]
  Mensaje de error: Condition was not met within 00:00:05.
     at WaitUntilAsync(...) line 223
     at CancelsVariantJobImmediatelyWhenAnOutputOpens() line 292
Con error! - Con error: 2, Superado: 0, Omitido: 0, Total: 2
```

### GREEN 1 y GREEN 2 (implementadas juntas, ver "Qué se implementó")

Tras implementar el branching en `ProcessJobAsync`, `BuildVariantArguments`, el cambio de filtro
en `RunLoopAsync`, y el paso de `job.Kind` en `FailAndCleanUp`/`RequeueAndCleanUp`:

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter "FullyQualifiedName~MediaNormalizationQueueTests"
```

```
Serie de pruebas para ...Renuevo.Presenter.Tests.dll (.NETCoreApp,Version=v10.0)
Correctas! - Con error: 0, Superado: 11, Omitido: 0, Total: 11, Duración: 3 s
```

(11 = 8 tests originales + `ProcessesVariantJobUsingMasterAsSource` +
`CancelsVariantJobImmediatelyWhenAnOutputOpens` + `BuildVariantArgumentsMatchesDesignSection8`,
este último agregado para verificar `BuildVariantArguments` de forma directa, análogo al test
existente `BuildMasterArgumentsIncludesExplicitBitrate`.)

## Verificación de suite completa

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
→ Compilación correcta. 0 Advertencia(s), 0 Errores.

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
```
→ `Correctas! - Con error: 0, Superado: 97, Omitido: 0, Total: 97, Duración: 8 s`

Se repitió build + suite completa una segunda vez (sin `--no-restore`/tras `git add`, antes del
commit) con el mismo resultado: build correcta, 97/97.

## Ejecuciones repetidas de `MediaNormalizationQueueTests` (5x)

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter "FullyQualifiedName~MediaNormalizationQueueTests"
```

5 corridas consecutivas, todas: `Con error: 0, Superado: 11, Omitido: 0, Total: 11, Duración: 3 s`.
Sin flakiness observada.

## `git diff --check` / `git status --short`

`git diff --check` no reportó nada (sin problemas de whitespace).

`git status --short` antes del commit:
```
 M src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs
 M tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs
```

## Archivos modificados

- `src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs`
- `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs`

## Commit

`0b8920e` — `feat: process both master and 720p jobs in the queue` (rama
`stage3b-playback-profiles`, worktree `C:\Users\pmpel\projects\renuevo-presenter-stage3b`).
**Local únicamente, no se hizo `git push`.**

## Auto-revisión

- **Completitud:** ambos pares RED/GREEN del brief cubiertos; además se agregó un test unitario
  directo de `BuildVariantArguments` (no exigido explícitamente por el brief pero cubierto por el
  criterio de auto-revisión "BuildVariantArguments matches design section 8 exactly including
  `-b:v 3M`").
- **Correctitud de concurrencia:** no se tocó la estructura del loop/lock (`_lock`,
  `_currentJobCts`, `NotifyOutputsChanged`, el re-check bajo lock en `ProcessJobAsync`, el
  `catch (OperationCanceledException) when (jobCts.IsCancellationRequested)`, el
  backoff vía `DelayOrExit` en el catch genérico del loop). El único cambio estructural del loop
  es el filtro de `job.Kind`, que ahora deja pasar ambos tipos en vez de descartar
  `variant_720p`; esto no reintroduce paralelismo (sigue siendo un solo `_currentJobCts` a la vez,
  un solo job procesado por iteración) ni cambia el chequeo de `_anyOutputOpen`.
- **Orden limpieza-antes-de-escritura-DB:** preservado para ambos kinds — `TryDeleteDirectory`
  siempre corre antes de `FailJob`/`RequeueInterruptedJob`/`Complete*Job` en los tres caminos
  (éxito, cancelación, fallo).
- **Calidad:** `BuildVariantArguments` verificado contra la sección 8 (incluye `-b:v 3M`, escala
  `1280:720:force_original_aspect_ratio=decrease`); destino final `variant-720p\{mediaId}.mp4`
  confirmado por test y por lectura del código.
- **Disciplina:** no se tocó `BackgroundPlayer`/`BackgroundSlot`/`TransitionFrame`/
  `PresentationSession`; no se agregaron dependencias, capas, ni configuración especulativa. El
  único cambio de alcance más allá de lo mínimo fue el test unitario extra de
  `BuildVariantArguments`, justificado por el propio criterio de auto-revisión del brief.
- **Testing:** todos los nuevos tests usan SQLite real (`LibraryDatabase`/`MediaLibrary` reales,
  sin mocks) y stubs `.cmd` para ffmpeg/ffprobe (nunca ffmpeg/ffprobe reales), siguiendo el estilo
  exacto ya establecido en el archivo (mismo patrón `WaitUntilAsync`/`TestGuardDuration`/
  `PollStep`).

## Concerns / pendientes

- Ninguno bloqueante. El único punto de diseño donde tomé una decisión no explicitada
  textualmente en el brief fue el nombre del archivo temporal para el job de variante
  (`tmp\{mediaId}\variant.mp4`, análogo a `master.mp4` para el máster) — es un detalle interno de
  implementación sin impacto observable fuera de la clase (el destino final,
  `variant-720p\{mediaId}.mp4`, sí está fijado por el diseño y coincide).
- No se re-verificó manualmente el comportamiento con FFmpeg/FFprobe reales (fuera de alcance de
  esta tarea; los tests usan stubs `cmd.exe` según la convención establecida del archivo).
