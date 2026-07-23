# Task 1 (plan 3B) — generar la variante 720p bajo demanda

Rama: `stage3b-playback-profiles` (worktree `C:\Users\pmpel\projects\renuevo-presenter-stage3b`).
Commit local: `a887f77 feat: generate the 720p variant on demand` (sin `push`).

## Qué se implementó

`src/Renuevo.Presenter/Library/MediaLibrary.cs`:

- `EnqueueVariantJob(Guid mediaId) : MediaJobRecord` — inserta un `ffmpeg_jobs` con
  `kind='variant_720p'`, `state='queued'`, `attempts=0`, y en la misma sección `lock` actualiza
  `media.status='optimizing'` de inmediato (antes de que cualquier worker llame
  `MarkJobRunning`).
- `CompleteVariantJob(Guid jobId, Guid mediaId, string variant720pPath)` — marca el job `done`,
  setea `media.variant_720p_path`, vuelve `media.status='ready'` y limpia `error_message` a
  `NULL`.
- `FailJob(Guid jobId, Guid mediaId, string kind, string errorMessage)` — firma nueva (agrega
  `kind`). `kind="master"` → `media.status='failed'` (comportamiento 3A sin cambios).
  `kind="variant_720p"` → `media.status='ready'` (el máster sigue usable), conservando
  `error_message`. Nunca toca `master_path` ni `variant_720p_path`.
- `RequeueInterruptedJob(Guid jobId, Guid mediaId, string kind)` — firma nueva (agrega `kind`).
  `kind="master"` → `media.status='pending'` (comportamiento 3A sin cambios, `attempts` no se
  incrementa, igual que antes). `kind="variant_720p"` → `media.status='ready'`. Nunca toca
  `master_path` ni `variant_720p_path`.

Todos los métodos nuevos/cambiados usan `lock (_database.ConnectionLock) { ... }` alrededor de
todo el cuerpo que toca la conexión, igual que el resto de la clase, y SQL parametrizado en el
mismo estilo (`CommandText` con `"""` para multilínea, `AddWithValue` por parámetro).

`src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs` — únicos dos cambios, ambos
compile-only, sin lógica nueva:

- `FailAndCleanUp`: `_library.FailJob(job.Id, job.MediaId, errorMessage)` →
  `_library.FailJob(job.Id, job.MediaId, "master", errorMessage)`.
- `RequeueAndCleanUp`: `_library.RequeueInterruptedJob(job.Id, job.MediaId)` →
  `_library.RequeueInterruptedJob(job.Id, job.MediaId, "master")`.

No se agregó manejo de `variant_720p` a `MediaNormalizationQueue.cs` (queda para Task 2); el loop
sigue ignorando jobs cuyo `Kind != "master"` sin cambios.

`tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs` — se agregaron 4 tests nuevos y se
actualizaron las 2 llamadas de 3A que rompían de firma (mismos nombres de test, sin duplicarlos):

- `EnqueueVariantJobSetsOptimizingImmediately`
- `CompleteVariantJobSetsVariantPathAndKeepsMediaReady`
- `FailJobOnVariantRevertsToReadyButKeepsMasterUsable`
- `RequeueInterruptedJobOnVariantRevertsToReadyKeepingMaster`
- `FailJobSetsErrorOnJobAndMedia` (3A) — actualizado a `FailJob(job.Id, media.Id, "master", "...")`.
- `RequeueInterruptedJobResetsWithoutIncrementingAttempts` (3A) — actualizado a
  `RequeueInterruptedJob(job.Id, media.Id, "master")`.

## Evidencia TDD

Los 6 pasos del brief se hicieron en batch para el RED (todos los tests nuevos + las 2 firmas
rotas se escribieron juntos), luego un solo build confirmó el RED colectivo, y una sola
implementación cubrió los GREEN 1/2/3/5 juntos, seguida de las dos regresiones explícitas.

### RED (build, todos los pasos 1–6 a la vez)

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```

Resultado exacto (7 errores de compilación, exactamente los esperados):

```
MediaLibraryTests.cs(127,18): error CS1501: Ninguna sobrecarga para el método 'FailJob' toma 4 argumentos
MediaLibraryTests.cs(142,18): error CS1501: Ninguna sobrecarga para el método 'RequeueInterruptedJob' toma 3 argumentos
MediaLibraryTests.cs(165,28): error CS1061: "MediaLibrary" no contiene una definición para "EnqueueVariantJob" ...
MediaLibraryTests.cs(182,28): error CS1061: "MediaLibrary" no contiene una definición para "EnqueueVariantJob" ...
MediaLibraryTests.cs(185,18): error CS1061: "MediaLibrary" no contiene una definición para "CompleteVariantJob" ...
MediaLibraryTests.cs(201,28): error CS1061: "MediaLibrary" no contiene una definición para "EnqueueVariantJob" ...
MediaLibraryTests.cs(221,28): error CS1061: "MediaLibrary" no contiene una definición para "EnqueueVariantJob" ...
7 Errores
```

Esto cubre RED 1 (`EnqueueVariantJob` no existe), RED 2 (`CompleteVariantJob` no existe), RED 3
(`FailJob` no toma `kind`), RED 5 (`RequeueInterruptedJob` no toma `kind`), y confirma que RED 4 y
RED 6 (las regresiones de 3A) tampoco compilaban con la firma vieja una vez agregado `kind` en las
llamadas — exactamente la razón esperada en cada caso: firma incompatible / método inexistente.

### GREEN (build, pasos 1/2/3/5 implementados juntos)

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```

```
Renuevo.Presenter -> ...\Renuevo.Presenter.dll
Renuevo.Presenter.Tests -> ...\Renuevo.Presenter.Tests.dll
Compilación correcta.
    0 Advertencia(s)
    0 Errores
```

### Tests de `MediaLibraryTests` (los 4 nuevos + las 2 actualizadas + el resto de la clase)

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter "FullyQualifiedName~MediaLibraryTests"
```

```
Correctas! - Con error: 0, Superado: 13, Omitido: 0, Total: 13, Duración: 987 ms
```

### RED 4 / RED 6 — regresiones re-ejecutadas explícitamente por nombre

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter "FullyQualifiedName~MediaLibraryTests.FailJobSetsErrorOnJobAndMedia|FullyQualifiedName~MediaLibraryTests.RequeueInterruptedJobResetsWithoutIncrementingAttempts"
```

```
1 archivos de prueba en total coincidieron con el patrón especificado.
Correctas! - Con error: 0, Superado: 2, Omitido: 0, Total: 2, Duración: 172 ms
```

`Superado: 2` confirma que corrieron exactamente esos dos tests (sin duplicados con otro nombre) y
que su comportamiento para `kind="master"` sigue byte-a-byte igual al de 3A.

## Verificación de suite completa

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
→ `Compilación correcta. 0 Advertencia(s) 0 Errores`

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
```
→ `Correctas! - Con error: 0, Superado: 94, Omitido: 0, Total: 94, Duración: 2 s`

```
git diff --check
```
→ sin salida (sin problemas de espacios en blanco).

```
git status --short
```
→ (antes de commitear) mostraba exactamente los 3 archivos de esta tarea modificados; después del
commit, árbol limpio.

## Archivos modificados

- `src/Renuevo.Presenter/Library/MediaLibrary.cs`
- `src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs`
- `tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs`

## Autorrevisión

- Completitud: los 6 pasos del brief están cubiertos, incluidas ambas regresiones re-ejecutadas
  por nombre explícito.
- SQL: mismo estilo que el resto de la clase (verbatim triple-comilla para multilínea,
  `AddWithValue` por parámetro, `ExecuteNonQuery`).
- `ConnectionLock`: usado en los 4 métodos nuevos/cambiados, cuerpo completo de cada método dentro
  del `lock`, igual que el resto de la clase.
- Disciplina de alcance: se revisó `MediaNormalizationQueue.cs` completo — no se agregó ninguna
  rama para `variant_720p` ni lógica nueva; sólo los dos literales `"master"` en los call sites de
  3A (`FailAndCleanUp`, `RequeueAndCleanUp`). Búsqueda de todos los callers de `FailJob`/
  `RequeueInterruptedJob`/`EnqueueVariantJob`/`CompleteVariantJob` en `src/Renuevo.Presenter`
  confirma que no hay otros call sites por actualizar.
- Corrección de transiciones de estado por `kind`: confirmado con los tests — `variant_720p` en
  `FailJob`/`RequeueInterruptedJob` revierte a `"ready"` (nunca `"pending"` ni `"failed"`) y nunca
  toca `master_path`; `"master"` mantiene exactamente el comportamiento de 3A (`"failed"`/
  `"pending"`, `attempts` sin incrementar en el requeue).
- No se tocó `BackgroundPlayer`, `BackgroundSlot`, `TransitionFrame`, `PresentationSession`.
- No se agregaron dependencias nuevas.

## Concerns / pendientes

- Ninguno. El comportamiento de `kind` que consumirá la Task 2 quedó fijado exactamente como
  describe el brief: `variant_720p` nunca deja el máster en un estado inutilizable, y las dos
  transiciones de `"master"` son idénticas a 3A.

## Commit

`a887f77 feat: generate the 720p variant on demand` — commit local únicamente, no se ejecutó
`git push` en ningún momento de esta tarea.
