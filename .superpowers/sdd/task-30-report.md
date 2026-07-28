# Task 30 — importar de FreeShow desde la UI

Fecha: 2026-07-28

Rama: `main` (repositorio principal).

Depende de: `docs/superpowers/specs/2026-07-28-song-and-bible-import-ui-design.md`, `docs/superpowers/plans/2026-07-28-song-and-bible-import-ui.md` (Task 1).

## Contexto

`FreeShowShowParser`, `FreeShowProjectParser` y `FreeShowImportPreview` ya existían y estaban probados desde la etapa 2, pero `MainWindow` no los usaba: no había ningún botón para importar. Esta task conecta esos backends a un botón real con vista previa de checkboxes.

## Cambio

**Lógica pura nueva** (`src/Renuevo.Presenter/Import/FreeShow/FreeShowFileImport.cs`):

- `FreeShowFileImport.Parse(string fileExtension, Stream stream)`: rutea `.show` a `FreeShowShowParser.Parse` (un solo `SongDraft`), y cualquier otra extensión a `FreeShowProjectParser.Parse` (que ya maneja texto plano o ZIP). No toca ningún parser existente.
- `FreeShowFileImport.BuildRows(IReadOnlyList<FreeShowImportResult>)`: mapea el resultado de `FreeShowImportPreview.Evaluate` a `FreeShowPreviewRow`, una fila mutable por draft con `IsSelected` por defecto en `!IsDuplicate`.
- `FreeShowPreviewRow`: clase mutable (no record) con `Draft`, `IsDuplicate`, `DuplicateOfTitle`, `IsSelected` (settable, editada desde el checkbox) y `StatusLabel` (helper de sólo lectura para el binding de la UI: "Nueva" o "Ya existe: {título}", no estaba en la interfaz exacta del plan pero evita un `DataTrigger`/`MultiBinding` en XAML para un texto derivado trivial).

**UI nueva** (sin test automatizado, mismo precedente que `OnImportMedia`):

- `FreeShowImportPreviewWindow.xaml`/`.xaml.cs`: recibe `IReadOnlyList<FreeShowPreviewRow>` por constructor, los muestra en un `ListBox` con `CheckBox` (`IsChecked` TwoWay a `IsSelected`) + título + `StatusLabel`. Botones "Importar seleccionadas" (`DialogResult = true`) y "Cancelar" (`DialogResult = false`). Expone `SelectedRows`.
- `MainWindow.xaml`: botón "Importar de FreeShow…" en la pestaña Canciones.
- `MainWindow.xaml.cs`: `OnImportFreeShow` — `OpenFileDialog` filtrado a `*.show;*.fsproject;*.zip` → abre el stream → `FreeShowFileImport.Parse` (si falla: `MessageBox` con el motivo, corta ahí, no abre vista previa) → `FreeShowImportPreview.Evaluate(_songLibrary, drafts)` → `FreeShowFileImport.BuildRows(...)` → abre `FreeShowImportPreviewWindow` modal → si el operador confirma, `_songLibrary.Create(row.Draft)` por cada fila en `SelectedRows` (nunca `Update`) → `SearchSongs()` para refrescar la lista.

## TDD — evidencia RED/GREEN exacta

**RED 1 / GREEN 1** — `ParseRoutesShowExtensionToSingleSongParser`:
```
RED:   error CS0103: El nombre 'FreeShowFileImport' no existe en el contexto actual
       (CS0103 en vez del CS0246 anticipado en el plan porque el símbolo se usa en
       posición de expresión —llamada estática—, no como referencia de tipo; falla
       por la misma razón esperada: el tipo no existe todavía)
GREEN: Superado: 1, Total: 1
```

**RED 2 / GREEN 2** — `ParseRoutesOtherExtensionsToProjectParser`:
```
RED:   System.NotSupportedException : Extensión de archivo no soportada: '.fsproject'.
       (falla por la razón esperada: la rama por defecto todavía no enruta a
       FreeShowProjectParser)
GREEN: Superado: 2, Total: 2
```

**RED 3 / GREEN 3** — `BuildRowsMarksNewDraftsSelectedAndDuplicatesUnselected`:
```
RED:   error CS0117: 'FreeShowFileImport' no contiene una definición para 'BuildRows'
GREEN: Superado: 105, Total: 105 (suite completa)
```

## Verificación

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 105, Omitido: 0, Total: 105, Duración: 5 s

git diff --check → exit code 0 (limpio)
```

## Prueba manual — resultado real

Confirmé antes de la prueba del usuario que el ejecutable arranca sin excepción (timeout de 8s, código de salida 124 por timeout, no un crash, sin procesos colgados). El click-through real no lo pude hacer yo mismo (sin manejo interactivo de displays/diálogos en esta sesión, mismo límite que `task-29-report.md`), así que quedó pendiente de que el usuario lo probara con la GUI real.

**El usuario probó manualmente los dos pasos del plan y confirmó que pasaron:**
1. Importar el `.show` de fixture (`tests\Renuevo.Presenter.Tests\Import\fixtures\sample.show`) → apareció en la vista previa como "Nueva", confirmó, apareció en la lista de canciones, se pudo agregar a una lista de presentación.
2. Reimportar el mismo archivo → la vista previa lo marcó como "Ya existe: Cuán Grande Es Él", destildado por default.

Sin hallazgos. Task 1 cerrada.

## Concerns / pendientes

- Ninguno de código. El único pendiente es la verificación manual en un entorno con GUI real, arriba.

## Commits

Ambos locales, sin `push`:

```
2c53e99 feat: parse and preview FreeShow imports before creating songs
4f91718 feat: add the FreeShow import button and preview dialog to MainWindow
```

`git status --short` tras ambos commits: limpio (sin cambios pendientes de esta task).
