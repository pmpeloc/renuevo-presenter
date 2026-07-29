# Task 32 — editor de canciones (crear/editar)

Fecha: 2026-07-28

Rama: `main` (repositorio principal).

Depende de: `docs/superpowers/specs/2026-07-28-song-editor-design.md`, `docs/superpowers/plans/2026-07-28-song-editor.md` (las 4 tasks). Sigue a [task-31-report.md](task-31-report.md).

## Contexto

Hasta ahora la única forma de cargar canciones era importarlas de FreeShow. Esta etapa agrega un editor propio (`SongEditorWindow`) para crear una canción desde cero o editar una existente (letra y estructura), sin depender de FreeShow y sin tocar fondo/tema/transición — decisión explícita del diseño, sección 1: el fondo sigue siendo una acción en vivo aparte.

## Cambios por task

### Task 1 — `SongEditorModel` (lógica pura)

`src/Renuevo.Presenter/Library/SongEditorModel.cs` (nuevo): `SongEditorSlide`, `SongEditorSection` y `SongEditorModel` — estado editable en memoria (metadata + secciones con diapositivas ordenadas + secuencia que puede repetir secciones), con:
- `Blank()` / `FromRecord(SongRecord)` — construcción para "nueva" o "editar" (`Id`/`ExpectedRevision` sólo poblados en este último caso, para poder llamar `SongLibrary.Update`/`Delete` después).
- `AddSection`/`AddSlide` — generan `Key`/`Id` con `Guid.NewGuid().ToString()`, mismo criterio que ya usan los `Id` de diapositiva de FreeShow.
- `Validate()` — título no vacío, al menos una sección con al menos una diapositiva, toda clave de `Sequence` debe existir en `Sections`, `Sequence` no vacía.
- `ToDraft()` — conversión a `SongDraft` para `SongLibrary.Create`/`Update`, asumiendo `Validate()` ya vacío.

Sin acceso a SQLite ni a UI: sólo usa los tipos `SongRecord`/`SongDraft`/`SongSection`/`SlideSnapshot` que ya existían.

### Task 2 — ventana del editor: metadata y estructura

`SongEditorWindow.xaml`/`.xaml.cs` (nuevo): campos de metadata (`TextBox` directos, sin binding WPF — se leen/escriben en código, mismo estilo code-behind del resto del repo), lista de secciones con +/Quitar/Subir/Bajar, y al seleccionar una sección su lista de diapositivas (preview de primera línea) con +/Quitar/Subir/Bajar y un `TextBox` grande para el texto de la diapositiva seleccionada. El nombre de una sección nueva se pide con un diálogo modal construido enteramente en código (`TextBox` + Aceptar/Cancelar) dentro del mismo `.xaml.cs` — no se agregó ningún archivo ni dependencia nueva para eso.

### Task 3 — secuencia

Se agregó a la misma ventana: lista de secuencia (`ListBox` mostrando el `Label` de la sección en cada posición, permite repetidos), un `ComboBox` de secciones existentes + "Agregar a la secuencia", "Quitar de la secuencia" (por posición seleccionada, no por clave — se puede quitar una repetición puntual sin afectar otra), Subir/Bajar. Quitar una sección de "Estructura" ahora también quita automáticamente cualquier referencia suya en `Sequence` (`_model.Sequence.RemoveAll(key => key == section.Key)`), para que el estado que la propia UI puede producir nunca choque con lo que `Validate()` rechaza.

### Task 4 — conectar todo

`MainWindow.xaml`/`.xaml.cs`: botones "Nueva canción…" (abre el editor con `SongEditorModel.Blank()`) y "Editar" (habilitado sólo con una canción seleccionada en `SongResultsListBox`, abre el editor precargado con `SongEditorModel.FromRecord(_songLibrary.Find(id))`). Ambos refrescan `SearchSongs()` si la ventana cierra con éxito (`ShowDialog() == true`).

**Desvío respecto al mapa de archivos del plan:** la sección "Archivos" de la Task 4 sólo listaba `MainWindow.xaml`/`.xaml.cs`, pero el comportamiento descrito en el propio plan ("Botón Guardar en la ventana: ... `_songLibrary.Create`/`Update`... Botón Eliminar canción: ... `_songLibrary.Delete`...") sólo puede vivir en el objeto que tiene la referencia a `SongLibrary`. Verifiqué el diseño y el plan de nuevo antes de decidir: no hay otra lectura razonable, así que agregué esos tres botones (Guardar/Cancelar/Eliminar canción) directamente a `SongEditorWindow.xaml`/`.xaml.cs` como parte de esta task, recibiendo `SongLibrary` en su constructor. Lo dejo documentado en vez de asumirlo en silencio.

Comportamiento de los botones nuevos en `SongEditorWindow`:
- **Guardar:** `model.Validate()` → si hay errores, `MessageBox` listándolos, la ventana no se cierra. Si es válido: `ToDraft()` → `Create` (nueva) o `Update(Id, ExpectedRevision, draft)` (existente) → `ConcurrencyException` capturada con un `MessageBox` explicando que la canción cambió desde que se abrió el editor, sin guardar, sin cerrar la ventana. Éxito → `DialogResult = true`.
- **Cancelar:** `DialogResult = false`, no toca la base.
- **Eliminar canción:** oculto al crear una canción nueva (`DeleteSongButton.Visibility` según `model.Id`); confirmación Sí/No → `SongLibrary.Delete(id)` → `DialogResult = true`.

## TDD

Task 1, único cambio de comportamiento puro de esta etapa: 8 pasos RED/GREEN reales, cada uno con build ejecutado y el error de compilación o el mensaje de aserción exacto registrado antes de escribir el código mínimo:

| Paso | Test | RED real |
|---|---|---|
| 1 | `BlankStartsEmpty` | `CS0103: El nombre 'SongEditorModel' no existe en el contexto actual` |
| 2 | `FromRecordCopiesAllFields` | `CS0117: 'SongEditorModel' no contiene una definición para 'FromRecord'` |
| 3 | `AddSectionAndAddSlideGenerateUniqueKeys` | `CS1061` x4 (`AddSection`/`AddSlide` no existen) |
| 4 | `ValidateRejectsEmptyTitle` | `CS1061: ... no contiene una definición para 'Validate'` |
| 5 | `ValidateRejectsNoSectionsOrEmptySections` | `Assert.NotEmpty() Failure: Collection was empty` |
| 6 | `ValidateRejectsSequenceReferencingUnknownSection` | `Assert.Contains() Failure: Filter not matched in collection` (`Collection: []`) |
| 7 | `ValidateRejectsEmptySequence` | `Assert.Contains() Failure: Filter not matched in collection` (`Collection: []`) |
| 8 | `ToDraftProducesEquivalentSongDraft` | `CS1061: ... no contiene una definición para 'ToDraft'` |

Cada GREEN se verificó ejecutando la suite filtrada a `SongEditorModelTests` antes de avanzar al siguiente paso.

Tasks 2-4 son ventanas WPF sin lógica pura nueva (mismo precedente que el resto de la UI de este repo): sin test automatizado, verificadas por build/suite completa y, donde fue posible, revisión de código.

## Verificación — evidencia exacta de esta sesión

Ejecutado después de cada task (4 veces, resultado idéntico cada vez salvo el conteo de tests que fue subiendo con la Task 1):

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores. (las 4 veces)

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 113, Omitido: 0, Total: 113, Duración: ~5 s
    (105 preexistentes + 8 nuevos de SongEditorModelTests; el número se mantuvo en 113
     para las tasks 2-4 porque no agregan tests automatizados, según el plan)

git diff --check → sin salida (limpio) las 4 veces
git status --short → limpio antes de cada commit, salvo los archivos nuevos/modificados de la task en curso
```

## Prueba manual — pendiente de confirmación del usuario

No pude completar el click-through real: no tengo manejo interactivo de una GUI WPF en esta sesión (mismo límite documentado en los reportes de las tasks 29-31). Lo que sí verifiqué leyendo el código, sin ejecutar la app:

- **Garantía de no-mutación en vivo (sección 3 del diseño):** confirmé en `PresentationSnapshotBuilder.FromSong` (`src/Renuevo.Presenter/Library/PresentationSnapshotBuilder.cs:11-25`) que copia el texto de cada diapositiva a una lista nueva de `SlideSnapshot` (que ya es un `record` inmutable) dentro de un `PresentationItemSnapshot` nuevo, sin guardar ninguna referencia al `SongRecord` ni a sus `SongSection`. `SongLibrary.Update` (que llama `OnSave`) sólo hace un `UPDATE` SQL y devuelve un `SongRecord` nuevo; no muta el que ya se usó para construir un snapshot anterior. Estructuralmente, guardar una edición no puede alterar una lista de presentación ya cargada.
- **`Validate()` rechaza toda `Sequence` con clave inexistente en `Sections`:** cubierto por `ValidateRejectsSequenceReferencingUnknownSection` (test automatizado, en verde).
- **Ningún control de fondo/tema/transición en `SongEditorWindow`:** confirmado revisando el `.xaml` completo — sólo metadata, estructura y secuencia, tal como exige el alcance.

**Pendiente de que el usuario confirme con la GUI real** (no lo doy por hecho): crear una canción de punta a punta, verla en la lista de canciones, cargarla en una lista de presentación, editarla (cambiar letra), confirmar que la lista ya cargada con la versión vieja no cambia, eliminarla y confirmar que desaparece de la lista de resultados.

## Bug encontrado en prueba manual del usuario (post-reporte inicial) y corregido

El usuario empezó el click-through real y, al tocar "Guardar" en una canción nueva con "Título" visiblemente lleno (`Nueva Canción`), la app mostró "El título no puede estar vacío."

**Causa raíz:** `LoadMetadataFields()` copia el modelo → `TextBox` al abrir la ventana, pero no existía el camino inverso. `OnSave` llamaba `_model.Validate()`/`_model.ToDraft()` directo sobre `_model`, que nunca se había actualizado con lo que el operador tipeó en Título, Autor, Compositor, Editorial, Copyright, CCLI, Año o Tonalidad — no era sólo el título, los ocho campos se habrían descartado en silencio.

**Fix:** `SongEditorWindow.xaml.cs` — nuevo método `SaveMetadataFields()` que copia los ocho `TextBox` de vuelta a `_model` (con `NullIfEmpty` para los opcionales y `int.TryParse` para Año), invocado al principio de `OnSave` antes de `Validate()`.

Verificación en esta sesión: build limpio (0/0), suite completa 113/113, `git diff --check` sin salida. El usuario reabrió la app, reintentó Guardar y confirmó que ahora funciona.

**Checklist de punta a punta — confirmado por el usuario (2026-07-28):** crear canción, cargarla en una lista de presentación, editarla, confirmar que la lista ya cargada con la versión vieja no cambia, y eliminarla. El usuario reportó "probado funciona" sobre el conjunto completo tras la corrección del bug de metadata; no se registró ningún desglose paso a paso adicional de su parte.

## Concerns / pendientes

- Ninguno pendiente de prueba manual: el checklist de punta a punta quedó confirmado por el usuario (ver arriba).
- Desvío de archivos documentado arriba (Task 4 tocó también `SongEditorWindow.xaml`/`.xaml.cs`, no sólo `MainWindow`), por ser la única lectura consistente con el comportamiento que el propio plan describe.
- Nada más fuera de alcance: no se tocó fondo/tema/transición, no se agregó Tempo/Compás/Duración, no se agregó deshacer propio ni límite de caracteres, no se tocaron categorías/carpetas.

## Commits

Todos locales, sin `push`:

```
f3d6191 feat: add the in-memory song editor model
d8e162d feat: add the song editor window with metadata and structure
5336fa5 feat: add the sequence editor to the song editor window
9c7599a feat: wire the song editor into MainWindow
2901a34 fix: copy the metadata fields back into the model before saving
```

## Estado final del repositorio

```
git status --short → (limpio, salvo este mismo reporte antes de agregarlo)

git log -6 --oneline --decorate (antes del commit de este reporte)
9c7599a (HEAD -> main) feat: wire the song editor into MainWindow
5336fa5 feat: add the sequence editor to the song editor window
d8e162d feat: add the song editor window with metadata and structure
f3d6191 feat: add the in-memory song editor model
9312488 docs: design and plan the song editor (create/edit, no background)
f71028e docs: record user manual test results for FreeShow/Bible import UI
```

Este reporte se agrega en un commit posterior (`docs: report the song editor tasks (task 32)`, hash exacto confirmado después del commit, ver `git log`). Todos los commits de esta sesión son locales; no se ejecutó `git push`.
