# Conectar importación de FreeShow y Biblias a la UI — plan

> **Para trabajadores agénticos:** SUB-SKILL OBLIGATORIA: usar `superpowers:executing-plans` para ejecutar este plan tarea por tarea. Aplicar `superpowers:test-driven-development` en cada cambio de comportamiento y `superpowers:verification-before-completion` antes de declarar terminada la etapa.

**Goal:** conectar `FreeShowShowParser`/`FreeShowProjectParser`/`FreeShowImportPreview` y `BibleXmlParser`/`BibleLibrary.Import` (ya probados desde la etapa 2) a botones reales en `MainWindow`. Nada de lógica de parseo/importación nueva.

**Depende de:** `docs/superpowers/specs/2026-07-28-song-and-bible-import-ui-design.md` (aprobado 2026-07-28).

**Architecture:** un archivo nuevo con una función de ruteo pura (`FreeShowFileImport`), una ventana de vista previa nueva (`FreeShowImportPreviewWindow`), y wiring en `MainWindow`. Sin interfaces, sin DI, sin MVVM framework — mismo patrón que el resto del repo (code-behind directo).

**Global Constraints:** nunca hacer `Update` sobre una canción existente desde este flujo (sólo `Create`); nunca sobrescribir nada sin que el operador lo elija explícitamente marcando el checkbox.

---

## Mapa de archivos

```text
src/Renuevo.Presenter/
├── Import/FreeShow/
│   └── FreeShowFileImport.cs (nuevo)
├── FreeShowImportPreviewWindow.xaml (nuevo)
├── FreeShowImportPreviewWindow.xaml.cs (nuevo)
├── MainWindow.xaml (modificar)
└── MainWindow.xaml.cs (modificar)
tests/Renuevo.Presenter.Tests/
├── Import/FreeShow/FreeShowFileImportTests.cs (nuevo)
└── FreeShowImportPreviewRowTests.cs (nuevo)
```

## Task 1: importar de FreeShow

**Archivos:** crear `Import/FreeShow/FreeShowFileImport.cs`, `FreeShowImportPreviewWindow.xaml`/`.xaml.cs`, modificar `MainWindow.xaml`/`.xaml.cs`.

**Interfaz exacta:**

```csharp
namespace Renuevo.Presenter.Import.FreeShow;

public static class FreeShowFileImport
{
    // Rutea por extensión: ".show" -> un solo SongDraft (FreeShowShowParser.Parse, texto);
    // cualquier otra extensión (".fsproject", ".zip", o sin extensión) -> FreeShowProjectParser.Parse
    // (stream, maneja texto plano O zip). Función pura, sin acceso a disco propio: recibe el
    // contenido ya abierto por el caller.
    public static IReadOnlyList<SongDraft> Parse(string fileExtension, Stream stream);
}

// Fila de la vista previa: una por SongDraft, con el estado de duplicado ya resuelto y si
// el operador la va a importar. Clase mutable (no record) porque IsSelected se edita desde el
// checkbox de la UI.
public sealed class FreeShowPreviewRow
{
    public FreeShowPreviewRow(SongDraft draft, bool isDuplicate, string? duplicateOfTitle);
    public SongDraft Draft { get; }
    public bool IsDuplicate { get; }
    public string? DuplicateOfTitle { get; }
    public bool IsSelected { get; set; } // default = !IsDuplicate, seteado por BuildRows
}

public static class FreeShowFileImport
{
    // (mismo tipo estático que arriba; ampliado acá para no repetir el bloque)
    public static IReadOnlyList<FreeShowPreviewRow> BuildRows(IReadOnlyList<FreeShowImportResult> evaluated);
}
```

- [ ] **RED 1:** `FreeShowFileImportTests.ParseRoutesShowExtensionToSingleSongParser` — un `.show` con el JSON `[id, show]` esperado por `FreeShowShowParser`, confirmar que `Parse(".show", stream)` devuelve una lista de 1 elemento con el título correcto. Ejecutar y confirmar `CS0246` (`FreeShowFileImport` no existe).
- [ ] **GREEN 1:** implementar la rama `.show` (leer el stream como texto, `FreeShowShowParser.Parse`, envolver en lista de 1).
- [ ] **RED 2:** `ParseRoutesOtherExtensionsToProjectParser` — un `.fsproject` con `{"shows": {...}}` (2 shows), confirmar 2 elementos.
- [ ] **GREEN 2:** implementar la rama por defecto (`FreeShowProjectParser.Parse(stream)`).
- [ ] **RED 3:** `BuildRowsMarksNewDraftsSelectedAndDuplicatesUnselected` — usar `FreeShowImportPreview.Evaluate` sobre una lista con un `NewSong` y un `PossibleDuplicateSong` (mismo patrón que los tests existentes de `FreeShowImportPreview`), confirmar que `BuildRows` produce dos filas: la nueva con `IsSelected == true`, `IsDuplicate == false`; la duplicada con `IsSelected == false`, `IsDuplicate == true`, `DuplicateOfTitle` igual al título de la canción existente.
- [ ] **GREEN 3:** implementar `BuildRows` mapeando `NewSong`/`PossibleDuplicateSong` (pattern match) a `FreeShowPreviewRow`.
- [ ] Suite completa + commit (`feat: parse and preview FreeShow imports before creating songs`).

**UI (sin test automatizado — mismo precedente que `OnImportMedia`/diálogos existentes):**

- [ ] `FreeShowImportPreviewWindow`: recibe `IReadOnlyList<FreeShowPreviewRow>` por constructor, los muestra en un `ListBox` con `CheckBox` (`IsChecked` bindeado a `IsSelected`, `TwoWay`) + `TextBlock` de título + `TextBlock` gris con "Nueva" o "Ya existe: {DuplicateOfTitle}". Botones "Importar seleccionadas" (cierra con `DialogResult = true`) y "Cancelar" (`DialogResult = false`). Expone `SelectedRows` (las que quedaron con `IsSelected == true` al confirmar).
- [ ] `MainWindow`: botón "Importar de FreeShow…" (`OnImportFreeShow`) → `OpenFileDialog` (`Filter = "Archivos de FreeShow (*.show;*.fsproject;*.zip)|*.show;*.fsproject;*.zip"`) → abre el stream, `FreeShowFileImport.Parse(extensión, stream)` → si falla: `MessageBox` con el motivo, cortar acá. Si OK: `FreeShowImportPreview.Evaluate(_songLibrary, drafts)` → `FreeShowFileImport.BuildRows(...)` → abrir `FreeShowImportPreviewWindow` modal. Si el operador confirma: `_songLibrary.Create(row.Draft)` por cada fila en `SelectedRows`, después `SearchSongs()` para refrescar la lista.
- [ ] Prueba manual: importar un `.show` real de FreeShow, confirmar que aparece en la vista previa como "Nueva", confirmar, verificar que aparece en la lista de canciones y se puede agregar a una lista de presentación. Repetir la importación del mismo archivo y confirmar que la vista previa la marca como "Ya existe" y viene destildada por default.
- [ ] Build Release + suite completa + commit (`feat: add the FreeShow import button and preview dialog to MainWindow`).

## Task 2: importar Biblias

**Archivos:** modificar `MainWindow.xaml`/`.xaml.cs`. Sin archivos nuevos, sin lógica pura nueva que testear (a diferencia de FreeShow, acá no hay vista previa ni ruteo por extensión — es un llamado directo).

- [ ] Botón "Importar Biblia…" (`OnImportBible`) en la pestaña Biblia → `OpenFileDialog` (`Filter = "Archivos XML (*.xml)|*.xml"`) → `BibleXmlParser.Parse(stream)` → si falla: `MessageBox` con el motivo. Si OK: `_bibleLibrary.Import(versionName, versionAbbreviation, verses)`, después `RefreshBibleVersions()`.
- [ ] Prueba manual: importar un XML de Biblia real, confirmar que la nueva versión aparece en el combo, que se pueden navegar libro/capítulo/versículo, y que un versículo se puede agregar a una lista de presentación.
- [ ] Build Release + suite completa + `git diff --check` + commit (`feat: add the Bible import button to MainWindow`).

## Revisión independiente después de cada tarea

Mismo patrón que las etapas anteriores: RED/GREEN real, build Release + suite completa + `git diff --check`/`git status --short` con resultado exacto, commit local sin `push`, después de cada task.

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que este flujo nunca llama `SongLibrary.Update` (sólo `Create`).
- [ ] Confirmar que ninguna fila se importa sin que el operador la haya tildado explícitamente en la vista previa de FreeShow.
- [ ] Confirmar que los errores de parseo (FreeShow o Biblia) se muestran con `MessageBox` y no dejan la app en un estado a medio importar.
- [ ] Confirmar que todos los commits son locales y no hay `push`.
