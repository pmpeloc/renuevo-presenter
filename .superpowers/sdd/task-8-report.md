# Task 8 report: CRUD de canciones con concurrencia optimista (Task 2 del plan de biblioteca)

## Status

Implementada la Task 2 de `docs/superpowers/plans/2026-07-21-song-library-and-import.md`: `SongLibrary` sobre `LibraryDatabase` (Task 1, sin segunda conexión ni abstracción nueva), con `Create`/`Find`/`Search`/`Update`/`Delete` y concurrencia optimista local. Sin interfaces, sin DI, sin ORM.

## Archivos

- `Library/SongSection.cs`, `SongRecord.cs`, `SongDraft.cs`, `SongSummary.cs`, `ConcurrencyException.cs`: tipos de datos (records/excepción), sin comportamiento propio — no llevan test dedicado, se ejercitan a través de `SongLibraryTests` (mismo criterio que `SlideSnapshot`/`PresentationItemSnapshot` de la etapa 1).
- `Library/SongLibrary.cs`: clase sellada, recibe `LibraryDatabase` por constructor y reutiliza su única `Connection`.
- `tests/Renuevo.Presenter.Tests/Library/SongLibraryTests.cs`.

## TDD — seis ciclos RED/GREEN reales, en el orden pedido

1. **`CreateAssignsIdAndFirstRevision`** — RED: `CS0246: El nombre del tipo o del espacio de nombres 'SongLibrary' no se encontró` (la clase no existía). GREEN tras implementar `Create` (INSERT parametrizado + devuelve `SongRecord` con `Id` nuevo y `Revision=1`).
2. **`FindRoundTripsAllFields`** — RED: `CS1061: "SongLibrary" no contiene una definición para "Find"`. GREEN tras implementar `Find` + `ReadRecord` (deserializa `payload` JSON, reconstruye `Sections`/`Sequence`/metadatos). Verifica Author, Composer, Publisher, Copyright, Ccli, Year, Key, Sections (con sus Slides) y Sequence campo por campo contra el draft original.
3. **`SearchExcludesDeletedAndIsCaseInsensitive`** — RED: `CS1061` (`Search` no existía). Para no depender de `Delete` (Task posterior en el orden pedido), el test marca `deleted_at` directamente por SQL crudo contra `_database.Connection` — no usa `SongLibrary.Delete`, que todavía no estaba implementado en este paso. GREEN tras implementar `Search` (excluye `deleted_at IS NULL`, filtra con `LIKE` sobre `search_text` ya normalizado a minúsculas invariant, probado con el filtro en minúsculas y en mayúsculas).
4. **`UpdateWithCorrectRevisionIncrementsAndPersists`** — RED: `CS1061` (`Update` no existía). GREEN tras un primer `Update` **sin** todavía el chequeo de revisión (a propósito, para que el siguiente test tuviera un RED genuino y no uno ya resuelto de arrastre).
5. **`UpdateWithStaleRevisionThrowsAndWritesNothing`** — RED real y con la razón correcta: `Assert.Throws() Failure: No exception was thrown` (el `Update` del paso 4 todavía actualizaba sin validar revisión). GREEN tras cambiar el `UPDATE` a `WHERE id = $id AND revision = $expectedRevision RETURNING deleted_at` — si no matchea ninguna fila, `reader.Read()` devuelve `false` y se lanza `ConcurrencyException` sin haber escrito nada (atomicidad de una sola sentencia SQLite, no hace falta transacción explícita). El test confirma con un `Find` posterior que el título y la revisión siguen siendo los originales.
6. **`DeleteIsRecoverable`** — RED: `CS1061` (`Delete` no existía). GREEN tras implementar `Delete` (`UPDATE songs SET deleted_at = ...`, sin `DELETE` físico). Confirma que `Search(null)` ya no lo lista pero `Find` sigue devolviéndolo con `DeletedAt` no nulo.

Suite focal final: `dotnet test --filter FullyQualifiedName~SongLibraryTests` → 6/6.

## Ambigüedades resueltas (no cubiertas explícitamente por el diseño)

Documentadas acá en vez de decididas en silencio, como pidió el usuario:

- **`SongSummary`**: la sección 4 del diseño la usa como tipo de retorno de `Search` pero no define sus campos (a diferencia de `PlaylistSummary`, que sí los lista explícitamente). Elegí el mínimo necesario para lo que la sección 8 describe (`ListBox` de resultados con título, más `Id` para las acciones "Cargar ahora"/"Agregar a la lista"): `SongSummary(Guid Id, string Title)`. No agregué `UpdatedAt` ni otros metadatos porque nada en el diseño los pide todavía para esta lista.
- **`search_text` y "case-insensitive"**: el diseño no especifica la transformación exacta, solo que existe la columna indexada. Usé `title.ToLowerInvariant()` tanto al guardar como al armar el patrón `LIKE`, en vez de confiar en el case-folding ASCII-only nativo de SQLite (que no pliega correctamente acentos/Ñ en español). No hice plegado de acentos (eso es explícitamente para la detección de duplicados de FreeShow en la Task 4, un requisito distinto); esta task solo pedía "case-insensitive".
- **Coincidencia de `Search`**: interpreté `titleFilter` como substring (`LIKE '%...%'`), consistente con una caja de búsqueda con debounce (sección 8). No escapé `%`/`_` literales que el operador pudiera escribir — es una caja de búsqueda local sin implicancia de seguridad (parámetro ligado, no hay inyección SQL posible), así que un `%` tipeado por el operador simplemente actúa como comodín; lo dejo así por simplicidad y lo anoto por si en el futuro se pide escape literal.
- **`Update` sobre un `Id` inexistente**: el diseño solo dice que una revisión desalineada lanza `ConcurrencyException`; no distingue "no existe" de "existe pero con otra revisión". Con `WHERE id = $id AND revision = $expectedRevision`, ambos casos producen 0 filas afectadas y el mismo `ConcurrencyException` — es la consecuencia natural de la implementación más simple y no requiere lógica adicional para diferenciarlos.
- **`Update` y `DeletedAt` en el registro devuelto**: en vez de asumir `DeletedAt = null` en la respuesta (que sería incorrecto si alguien actualiza una canción ya borrada-recuperable), usé `RETURNING deleted_at` en la misma sentencia `UPDATE` para devolver el valor real sin una segunda consulta. Confirmé que la versión de SQLite empaquetada (vía `SQLitePCLRaw.bundle_e_sqlite3` 2.1.12, ver `task-7-report.md`) soporta `RETURNING` — la suite pasa con esto.

## Verificación completa (evidencia fresca de esta sesión)

```
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
OK .NET SDK 10.0.302
OK git version 2.54.0.windows.1
Entorno mínimo listo.

dotnet restore RenuevoPresenter.slnx --locked-mode
Determinando los proyectos que se van a restaurar...
Se ha restaurado C:\Users\pmpel\projects\renuevo-presenter\src\Renuevo.Presenter\Renuevo.Presenter.csproj (en 315 ms).
1 de 2 proyectos están actualizados para la restauración.

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false
Compilación correcta.
    0 Advertencia(s)
    0 Errores
Tiempo transcurrido 00:00:04.29

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
Correctas! - Con error:     0, Superado:    30, Omitido:     0, Total:    30, Duración: 535 ms

git diff --check
(sin salida, exit 0)

git status --short
(limpio después del commit)
```

Suite completa: 24 tests previos (etapas 1 y Task 1 de esta etapa) + 6 nuevos de `SongLibraryTests` = 30/30.

## Nota operativa durante la sesión

A mitad del ciclo TDD, el usuario abrió la app con `dotnet run` para probarla (preguntó cómo hacerlo) y el `.exe` quedó bloqueado, lo que rompió un `dotnet build` con `MSB3027`. Cerré el proceso `Renuevo.Presenter.exe` (`Stop-Process -Force`, sin pérdida de datos: solo era el ejecutable recién abierto, sin guardar nada) y reintenté el build sin problema. Mencionado acá porque interrumpe el flujo de verificación si vuelve a pasar durante Task 3+.

## Commit

Local únicamente, sin `push`:

```
34f1ede feat: add song CRUD with optimistic concurrency
7 files changed, 410 insertions(+)
create mode 100644 src/Renuevo.Presenter/Library/ConcurrencyException.cs
create mode 100644 src/Renuevo.Presenter/Library/SongDraft.cs
create mode 100644 src/Renuevo.Presenter/Library/SongLibrary.cs
create mode 100644 src/Renuevo.Presenter/Library/SongRecord.cs
create mode 100644 src/Renuevo.Presenter/Library/SongSection.cs
create mode 100644 src/Renuevo.Presenter/Library/SongSummary.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Library/SongLibraryTests.cs
```

## Concerns / pendientes

- `Search` no escapa `%`/`_` literales en el filtro de título (ver ambigüedades arriba) — cosmético, sin riesgo de seguridad porque el parámetro va ligado.
- `SongSummary` puede necesitar más campos cuando se implemente la Task 8 del plan (columna izquierda de `MainWindow`); por ahora solo `Id`/`Title` porque es lo único que pide el diseño actual.
- No se tocó Task 3 en adelante, según lo pedido — falta `PlaylistLibrary`, importadores, `PresentationSnapshotBuilder` y el rediseño de `MainWindow`.
- La discrepancia "cinco vs. seis tablas" y el pin de `SQLitePCLRaw.bundle_e_sqlite3` siguen documentados en `task-7-report.md`; no hubo novedades sobre ellos en esta task.
