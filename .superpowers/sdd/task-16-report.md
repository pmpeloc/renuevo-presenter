# Task 4 (task-16): esquema SQLite y CRUD de medios/trabajos

Estado: **DONE**.

## Resumen

Agregadas las tablas `media` y `ffmpeg_jobs` a la cadena `Ddl` existente de
`src/Renuevo.Presenter/Library/LibraryDatabase.cs` (texto idéntico al de la sección 4 del diseño
`docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md`), sin tocar las tablas de
la etapa 2 (`songs`/`playlists`/`playlist_items`/`bible_versions`/`bible_verses`).

Creados:

- `src/Renuevo.Presenter/Library/MediaRecord.cs`
- `src/Renuevo.Presenter/Library/MediaJobRecord.cs`
- `src/Renuevo.Presenter/Library/MediaLibrary.cs` — interfaz exacta del brief: `Create`,
  `EnqueueJob`, `NextQueuedJob`, `MarkJobRunning`, `CompleteMasterJob`, `FailJob`,
  `RequeueInterruptedJob`, `List`, `Find`, `ResetRunningJobsToQueued`.
- `tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs`

Mismo estilo que `SongLibrary`/`PlaylistLibrary`: ADO.NET plano vía `_database.Connection.CreateCommand()`,
SQL parametrizado con `$paramName`/`AddWithValue`, sin ORM, `Guid`/`DateTimeOffset` como texto
(`.ToString()`/`.ToString("o")`) parseados con el mismo `ParseTimestamp` privado estático
(`DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)`).

## Semántica de estados implementada (sección 5 del diseño, alcance de esta tarea = sólo `kind=master`)

- `MarkJobRunning(jobId, mediaId, kind)`: siempre pone el job en `running`; si `kind == "master"`
  también pone `media.status = "processing"` (transición exigida al **empezar** el job, no al
  terminar — el punto explícito de la nota del brief).
- `CompleteMasterJob`: job `done`; `media.master_path`/`has_audio`/`duration_seconds` completos,
  `status = "ready"`.
- `FailJob`: job `failed` con `error_message`; `media.status = "failed"` con el mismo mensaje
  (asume `kind=master`, tal como aclara el brief; `variant_720p` es etapa 3B).
- `RequeueInterruptedJob`: job vuelve a `queued` sin tocar `attempts`; `media.status` vuelve a
  `pending`.
- `ResetRunningJobsToQueued`: dos `UPDATE` independientes — todo job `running` → `queued`, todo
  medio `processing` → `pending`. Elegí no condicionar el `UPDATE` de `media` a la existencia de
  un job `running` asociado (mi primer borrador lo hacía con un `JOIN`/`IN`): la sección 9 del
  diseño describe la recuperación de arranque como dos reglas independientes ("cualquier
  `ffmpeg_jobs.state=running` pasa a `queued`"; "cualquier `media.status` en
  `processing`/`optimizing` sin un job `running` asociado vuelve a `pending`/`ready`"), y como esta
  tarea sólo conoce `kind=master` (no hay `optimizing` todavía), la regla simple "todo
  `processing` → `pending`" cubre ambos casos del diseño sin necesitar el `JOIN`. Es además más
  simple y más fiel al texto del brief ("running -> queued, media processing -> pending").

## Evidencia TDD (RED/GREEN por paso, comandos y salida exacta)

Comando usado en cada paso:
`dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --filter FullyQualifiedName~MediaLibraryTests`
(compilación implícita en cada corrida; sin `--no-build` mientras se iteraba, tal como sugiere la
tarea).

### RED/GREEN 1 — `CreateAssignsIdAndPendingStatus`

RED (antes de crear `MediaLibrary`/DDL):
```
C:\...\MediaLibraryTests.cs(11,22): error CS0246: El nombre del tipo o del espacio de nombres
'MediaLibrary' no se encontró (¿falta una directiva using o una referencia de ensamblado?)
```
GREEN tras agregar el DDL a `LibraryDatabase` e implementar `MediaLibrary.Create`:
```
Correctas! - Con error: 0, Superado: 1, Omitido: 0, Total: 1, Duración: 481 ms
```

### RED/GREEN 2 — `EnqueueJobCreatesQueuedJobLinkedToMedia`

RED:
```
error CS1061: "MediaLibrary" no contiene una definición para "EnqueueJob" ...
```
GREEN:
```
Correctas! - Con error: 0, Superado: 2, Omitido: 0, Total: 2, Duración: 124 ms
```

### RED/GREEN 3 — `NextQueuedJobReturnsOldestByCreationOrder`

RED:
```
error CS1061: "MediaLibrary" no contiene una definición para "NextQueuedJob" ...
```
GREEN:
```
Correctas! - Con error: 0, Superado: 3, Omitido: 0, Total: 3, Duración: 142 ms
```
(El test fuerza `created_at` distintos por SQL crudo para no depender de la resolución del reloj
al encolar dos jobs en la misma corrida.)

### RED/GREEN 4 — `MarkJobRunningUpdatesJobStateAndMediaStatus`

RED:
```
error CS1061: "MediaLibrary" no contiene una definición para "MarkJobRunning" ...
error CS1061: "MediaLibrary" no contiene una definición para "Find" ...
```
GREEN (implementados `MarkJobRunning` y `Find` juntos, el test necesita ambos):
```
Correctas! - Con error: 0, Superado: 4, Omitido: 0, Total: 4, Duración: 195 ms
```
El test verifica `state` del job por SQL crudo contra `_database.Connection` (no hay `FindJob`
público, mismo patrón que `SongLibraryTests`/`PlaylistLibraryTests`) y `Find(mediaId)!.Status ==
"processing"`.

### RED/GREEN 5 — `CompleteMasterJobUpdatesJobAndMedia`

RED:
```
error CS1061: "MediaLibrary" no contiene una definición para "CompleteMasterJob" ...
```
GREEN:
```
Correctas! - Con error: 0, Superado: 5, Omitido: 0, Total: 5, Duración: 228 ms
```

### RED/GREEN 6 — `FailJobSetsErrorOnJobAndMedia`

RED:
```
error CS1061: "MediaLibrary" no contiene una definición para "FailJob" ...
```
GREEN:
```
Correctas! - Con error: 0, Superado: 6, Omitido: 0, Total: 6, Duración: 234 ms
```

### RED/GREEN 7 — `RequeueInterruptedJobResetsWithoutIncrementingAttempts`

RED:
```
error CS1061: "MediaLibrary" no contiene una definición para "RequeueInterruptedJob" ...
```
GREEN:
```
Correctas! - Con error: 0, Superado: 7, Omitido: 0, Total: 7, Duración: 269 ms
```

### RED/GREEN 8 — `ListExcludesDeletedMedia` + `ResetRunningJobsToQueuedRecoversFromCrash`

RED:
```
error CS1061: "MediaLibrary" no contiene una definición para "List" ...
error CS1061: "MediaLibrary" no contiene una definición para "ResetRunningJobsToQueued" ...
```
GREEN (implementados `List` y `ResetRunningJobsToQueued` juntos):
```
Correctas! - Con error: 0, Superado: 9, Omitido: 0, Total: 9, Duración: 307 ms
```

`ResetRunningJobsToQueuedRecoversFromCrash` inserta un job `running` y marca `media.status =
'processing'` directamente por SQL crudo (sin pasar nunca por `MarkJobRunning` en esa corrida),
simulando el estado real que deja un cierre inesperado; luego llama
`MediaLibrary.ResetRunningJobsToQueued()` y confirma que ambos vuelven a `queued`/`pending`.

## Verificación de suite completa (Release)

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
```
Compilación correcta.
    0 Advertencia(s)
    0 Errores
```

```
dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
```

Primera corrida (antes de ajustar un test preexistente): **74/75**, un fallo esperado —
`LibraryDatabaseTests.CreatesSchemaOnFirstOpen` enumera la lista exacta de tablas del esquema y no
incluía `media`/`ffmpeg_jobs` todavía:
```
Assert.Equal() Failure: Collections differ
Expected: string[]     ["bible_verses", "bible_versions", "playlist_items", "playlists", "songs"]
Actual:   List<string> ["bible_verses", "bible_versions", "ffmpeg_jobs", "media", "playlist_items", ...]
```
Corregido actualizando esa lista esperada para incluir las dos tablas nuevas (consecuencia directa
y esperada del DDL que esta tarea agrega, no una regresión encubierta). Corrida final:
```
Correctas! - Con error: 0, Superado: 75, Omitido: 0, Total: 75, Duración: 770-860 ms
```

## `git diff --check` / `git status --short`

```
git diff --check
(sin salida — sin errores de espacios en blanco)

git status --short (antes del commit)
 M src/Renuevo.Presenter/Library/LibraryDatabase.cs
 M tests/Renuevo.Presenter.Tests/Library/LibraryDatabaseTests.cs
?? src/Renuevo.Presenter/Library/MediaJobRecord.cs
?? src/Renuevo.Presenter/Library/MediaLibrary.cs
?? src/Renuevo.Presenter/Library/MediaRecord.cs
?? tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs
```

## Commit

Local únicamente, **sin `git push`**:

```
63eaf00 feat: add media and FFmpeg job persistence
 6 files changed, 483 insertions(+), 1 deletion(-)
 create mode 100644 src/Renuevo.Presenter/Library/MediaJobRecord.cs
 create mode 100644 src/Renuevo.Presenter/Library/MediaLibrary.cs
 create mode 100644 src/Renuevo.Presenter/Library/MediaRecord.cs
 create mode 100644 tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs
```

Se hizo `git add` únicamente de los 6 archivos de esta tarea (incluye el ajuste necesario a
`LibraryDatabaseTests.cs`); nada más quedó en el árbol de trabajo tras el commit.

## Archivos modificados/creados

- `src/Renuevo.Presenter/Library/LibraryDatabase.cs` (modificado — DDL agregado, tablas de etapa 2
  intactas)
- `src/Renuevo.Presenter/Library/MediaRecord.cs` (nuevo)
- `src/Renuevo.Presenter/Library/MediaJobRecord.cs` (nuevo)
- `src/Renuevo.Presenter/Library/MediaLibrary.cs` (nuevo)
- `tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs` (nuevo, 9 tests)
- `tests/Renuevo.Presenter.Tests/Library/LibraryDatabaseTests.cs` (modificado — lista de tablas
  esperada actualizada)

## Autorrevisión

- **Completitud:** los 8 pasos RED/GREEN del brief, incluyendo los dos relacionados con
  recuperación (`ListExcludesDeletedMedia` y `ResetRunningJobsToQueuedRecoversFromCrash`).
- **Calidad:** SQL coincide con el estilo de `SongLibrary`/`PlaylistLibrary` (comandos separados,
  `$param`/`AddWithValue`, `"""` para SQL multilínea); sin ORM; transiciones de estado verificadas
  contra la sección 5 del diseño. Corregí en la propia sesión un `JOIN` innecesario en
  `ResetRunningJobsToQueued` (ver sección de semántica arriba) tras notar que no hacía falta y
  contradecía la lectura más simple del brief/diseño; los 75 tests siguen en verde tras el ajuste.
- **Disciplina:** la interfaz pública de `MediaLibrary` coincide exactamente con la del brief, sin
  miembros extra. No se tocó ninguna tabla ni clase de la etapa 2 salvo el ajuste de expectativa en
  `LibraryDatabaseTests` (consecuencia directa y necesaria, no alcance añadido).
- **Testing:** SQLite real vía `LibraryDatabase` sobre archivo temporal (mismo patrón
  `IDisposable`/`SqliteConnection.ClearAllPools()`/`File.Delete` que `SongLibraryTests`/
  `PlaylistLibraryTests`), sin mocks. El test de recuperación de crash inserta la fila `running`/
  `processing` por SQL crudo antes de llamar `ResetRunningJobsToQueued`, sin pasar por
  `MarkJobRunning` en esa corrida, tal como pide el brief.

## Concerns / pendientes

- `RequeueInterruptedJob` y `FailJob` no reciben `kind`, tal como especifica el brief; ambos
  asumen `kind=master` (comentario explícito del brief: `variant_720p` es etapa 3B). Cuando se
  implemente `variant_720p` en 3B habrá que revisar si estos dos métodos necesitan un parámetro
  `kind` o overloads nuevos para no volver `pending` un medio que en realidad debía volver a
  `ready`.
- No se implementó ningún cambio de comportamiento en `MediaNormalizationQueue`,
  `MediaImporter`/`MediaProbe`/`ProcessRunner` — fuera del alcance de esta tarea (persistencia
  únicamente), coherente con las tareas 1-3 ya reportadas.
