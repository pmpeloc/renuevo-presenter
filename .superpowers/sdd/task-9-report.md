# Task 9 report: listas de presentación ordenadas (Task 3 del plan de biblioteca)

## Status

Implementada la Task 3 de `docs/superpowers/plans/2026-07-21-song-library-and-import.md`: `PlaylistLibrary` sobre la misma `LibraryDatabase` que `SongLibrary` (sin segunda conexión, sin abstracción nueva). `Create`/`List`/`Find`/`AddItem`/`RemoveItem`/`Reorder`/`Delete` según las firmas de la sección 4 del diseño.

## Prueba manual previa (pedida por el usuario)

Antes de tocar código verifiqué que no hubiera ninguna instancia de la app corriendo (`Get-Process -Name "Renuevo.Presenter"` sin resultados) para evitar el bloqueo de build que ocurrió en la Task 2. No hizo falta `dotnet run` para esta task — no hay UI nueva, solo persistencia — así que no se lanzó la app.

## Archivos

- `Library/PlaylistItemRecord.cs`, `PlaylistItemDraft.cs`, `PlaylistSummary.cs`, `PlaylistRecord.cs`: tipos de datos, sin test dedicado (mismo criterio que `SongRecord`/`SongDraft` en la Task 2).
- `Library/PlaylistLibrary.cs`: clase sellada, recibe `LibraryDatabase` por constructor.
- `tests/Renuevo.Presenter.Tests/Library/PlaylistLibraryTests.cs`.

## TDD — siete ciclos RED/GREEN reales, en el orden pedido

A diferencia de `SongLibrary.Update` (Task 2), acá cada método de la API (`Create`, `List`, `AddItem`, `Find`, `Reorder`, `RemoveItem`, `Delete`) es independiente — no hace falta ningún truco de implementación parcial para forzar un RED genuino, porque cada test introduce un método que todavía no existe.

1. **`CreateAssignsId`** — RED: `CS0246: El nombre del tipo o del espacio de nombres 'PlaylistLibrary' no se encontró` (la clase no existía). GREEN tras implementar `Create` (INSERT + devuelve `PlaylistRecord` con `Items` vacío).
2. **`ListExcludesDeletedPlaylists`** — RED: `CS1061` (`List` no existía). Para no depender de `Delete` (Task posterior en el orden pedido), el test marca `deleted_at` por SQL crudo contra `_database.Connection`, igual que se hizo con `Search` en la Task 2. GREEN tras implementar `List` (`WHERE deleted_at IS NULL ORDER BY updated_at DESC`).
3. **`AddItemAppendsAtEndWithCorrectPosition`** — RED: `CS1061` (`AddItem` no existía, x2 llamadas). GREEN tras implementar `AddItem` (`SELECT COALESCE(MAX(position), -1) + 1 ...` seguido de `INSERT`).
4. **`FindReturnsItemsInPositionAscendingWithTypeAndRefIntact`** — RED: `CS1061` (`Find` no existía). GREEN tras implementar `Find` + `FindItems` (consulta separada de `playlist_items` ordenada por `position ASC`). El test usa un item `"song"` con `ItemRef` = Guid de canción como texto y otro `"bible_verse"` con `ItemRef` = `"{versionId}/Juan/3/16"` — ambos se persisten y devuelven como referencia opaca, sin resolver contenido (eso es Task 6).
5. **`ReorderChangesOrderWithoutDuplicatingOrLosingRows`** — RED: `CS1061` (`Reorder` no existía). GREEN tras implementar `Reorder`: recorre `itemIdsInOrder` dentro de una única transacción y hace `UPDATE ... SET position = índice WHERE id = ...` por cada uno; `Commit` al final. No hay `UNIQUE` sobre `(playlist_id, position)` en el esquema, así que no hay colisión transitoria al renumerar.
6. **`RemoveItemKeepsRelativeOrderOfOthers`** — RED: `CS1061` (`RemoveItem` no existía). GREEN tras implementar `RemoveItem` (`DELETE FROM playlist_items WHERE playlist_id = ... AND id = ...`).
7. **`DeleteIsRecoverable`** — RED: `CS1061` (`Delete` no existía). GREEN tras implementar `Delete` (`UPDATE playlists SET deleted_at = ...`, sin `DELETE` físico de la playlist). Confirma que `List()` ya no la lista pero `Find` sigue devolviéndola.

Suite focal final: `dotnet test --filter FullyQualifiedName~PlaylistLibraryTests` → 7/7.

## Ambigüedades resueltas (no cubiertas explícitamente por el diseño)

- **`RemoveItem` y renumeración**: la task pide "sacar un ítem sin romper la posición relativa de los demás", no "sin dejar huecos". Elegí `DELETE` físico de la fila sin renumerar las posiciones restantes (p. ej. si se borra la del medio de `0,1,2`, quedan `0,2`) — el orden relativo entre los ítems que quedan se preserva exactamente, que es lo que pide el test 6. `Reorder` sigue funcionando igual de bien después, porque renumera todo desde cero según la lista de IDs que recibe, sin asumir contigüidad previa.
- **`playlists.updated_at` en `AddItem`/`RemoveItem`/`Reorder`**: el diseño solo dice que `List()` ordena por `updated_at desc`, pero no dice qué operaciones deben tocar esa columna. No hay un método de "renombrar playlist" en esta task, así que `updated_at` se fija una sola vez en `Create` y no se actualiza al mutar ítems. Si en una task futura se agrega edición de metadata de la playlist, ahí se decide si además hay que tocar `updated_at` al mutar ítems.
- **`PlaylistItemDraft`/`PlaylistItemRecord` no validan `ItemType`** ("song" vs "bible_verse"): el diseño describe esos dos valores en comentario del DDL pero no pide una validación explícita en esta task, y `PresentationSnapshotBuilder` (Task 6) es quien realmente interpreta el campo. Lo dejé como `string` sin restricción, igual que especifica la firma de `PlaylistItemDraft(string ItemType, string ItemRef)` en la sección 4 del diseño.

## Verificación completa (evidencia fresca de esta sesión)

```
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
OK .NET SDK 10.0.302
OK git version 2.54.0.windows.1
Entorno mínimo listo.

dotnet restore RenuevoPresenter.slnx --locked-mode
Determinando los proyectos que se van a restaurar...
Se ha restaurado C:\Users\pmpel\projects\renuevo-presenter\src\Renuevo.Presenter\Renuevo.Presenter.csproj (en 1,91 s).
1 de 2 proyectos están actualizados para la restauración.

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false
Compilación correcta.
    0 Advertencia(s)
    0 Errores
Tiempo transcurrido 00:00:01.74

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
Correctas! - Con error:     0, Superado:    37, Omitido:     0, Total:    37, Duración: 492 ms

git diff --check
(sin errores; solo advertencias preexistentes de LF→CRLF en archivos ya trackeados, exit 0)

git status --short
(limpio después del commit)
```

Suite completa: 30 tests previos (etapas 1 y Tasks 1-2 de esta etapa) + 7 nuevos de `PlaylistLibraryTests` = 37/37.

## Nota operativa

Al hacer `git commit`, apareció un `.git/HEAD.lock` huérfano de 0 bytes (mismo patrón que en sesiones anteriores). Confirmé con `ps aux | grep git` que no había ningún proceso git corriendo antes de borrarlo, y el commit se completó sin pérdida de datos.

## Commit

Local únicamente, sin `push`:

```
7c1c3e3 feat: add ordered presentation playlists
6 files changed, 311 insertions(+)
create mode 100644 src/Renuevo.Presenter/Library/PlaylistItemDraft.cs
create mode 100644 src/Renuevo.Presenter/Library/PlaylistItemRecord.cs
create mode 100644 src/Renuevo.Presenter/Library/PlaylistLibrary.cs
create mode 100644 src/Renuevo.Presenter/Library/PlaylistRecord.cs
create mode 100644 src/Renuevo.Presenter/Library/PlaylistSummary.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Library/PlaylistLibraryTests.cs
```

## Concerns / pendientes

- `RemoveItem` puede dejar huecos en `position` (ver ambigüedad arriba) — no rompe ningún contrato actual (`Find` ordena por `position ASC` sin asumir contigüidad), pero si una task futura necesita posiciones contiguas hay que revisarlo.
- `updated_at` de la playlist no se toca al agregar/quitar/reordenar ítems — documentado arriba, a revisar si se agrega edición de metadata.
- No se tocó Task 4 en adelante, según lo pedido — falta el importador FreeShow, el importador de Biblias XML, `PresentationSnapshotBuilder` y el rediseño de `MainWindow`.
- Las discrepancias/decisiones de Tasks 1 y 2 (cinco vs. seis tablas, pin de `SQLitePCLRaw.bundle_e_sqlite3`, forma de `SongSummary`, etc.) siguen documentadas en `task-7-report.md` y `task-8-report.md`; no hubo novedades sobre ellas en esta task.
