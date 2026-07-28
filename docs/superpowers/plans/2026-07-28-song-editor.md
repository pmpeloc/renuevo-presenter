# Editor de canciones — plan

> **Para trabajadores agénticos:** SUB-SKILL OBLIGATORIA: usar `superpowers:executing-plans` para ejecutar este plan tarea por tarea. Aplicar `superpowers:test-driven-development` en cada cambio de comportamiento y `superpowers:verification-before-completion` antes de declarar terminada la etapa.

**Goal:** crear/editar canciones (letra y estructura) desde la app, sin depender de FreeShow. Sin fondo/tema/transición en este editor — eso sigue siendo una acción en vivo aparte.

**Depende de:** `docs/superpowers/specs/2026-07-28-song-editor-design.md` (aprobado 2026-07-28).

**Architecture:** una clase de modelo editable en memoria (`SongEditorModel`, lógica pura testeable) + una ventana nueva (`SongEditorWindow`, code-behind directo, sin MVVM framework) + wiring en `MainWindow`. Reutiliza `SongLibrary.Create`/`Update`/`Delete` tal cual existen.

**Global Constraints:** el editor nunca toca fondo/tema/transición. `Sequence` sólo puede referenciar claves de secciones que existan en `Sections` (nunca una clave huérfana). Guardar nunca muta un `PresentationItemSnapshot` ya cargado (ver sección 3 del diseño — ya garantizado por el código existente, no requiere cambios).

---

## Mapa de archivos

```text
src/Renuevo.Presenter/
├── Library/
│   └── SongEditorModel.cs (nuevo)
├── SongEditorWindow.xaml (nuevo)
├── SongEditorWindow.xaml.cs (nuevo)
├── MainWindow.xaml (modificar)
└── MainWindow.xaml.cs (modificar)
tests/Renuevo.Presenter.Tests/
└── Library/SongEditorModelTests.cs (nuevo)
```

## Task 1: modelo editable en memoria

**Archivos:** crear `Library/SongEditorModel.cs`, `tests/Renuevo.Presenter.Tests/Library/SongEditorModelTests.cs`.

**Interfaz exacta:**

```csharp
namespace Renuevo.Presenter.Library;

public sealed class SongEditorSlide
{
    public SongEditorSlide(string id, string text);
    public string Id { get; }
    public string Text { get; set; }
}

public sealed class SongEditorSection
{
    public SongEditorSection(string key, string label);
    public string Key { get; }
    public string Label { get; set; }
    public List<SongEditorSlide> Slides { get; } = [];
}

public sealed class SongEditorModel
{
    // null en Blank() (canción nueva); poblados por FromRecord para poder llamar
    // SongLibrary.Update(Id, ExpectedRevision, ...)/Delete(Id) desde MainWindow (Task 4).
    public Guid? Id { get; private set; }
    public int? ExpectedRevision { get; private set; }
    public string Title { get; set; } = "";
    public string? Author { get; set; }
    public string? Composer { get; set; }
    public string? Publisher { get; set; }
    public string? Copyright { get; set; }
    public string? Ccli { get; set; }
    public int? Year { get; set; }
    public string? Key { get; set; }
    public List<SongEditorSection> Sections { get; } = [];
    public List<string> Sequence { get; } = []; // claves de Sections, puede repetir

    public static SongEditorModel Blank();
    public static SongEditorModel FromRecord(SongRecord record); // precarga para editar

    public SongEditorSection AddSection(string label); // Key = Guid.NewGuid().ToString(), la agrega y la devuelve
    public SongEditorSlide AddSlide(SongEditorSection section, string text); // Id = Guid.NewGuid().ToString()

    public IReadOnlyList<string> Validate(); // mensajes de error; vacío = válido
    public SongDraft ToDraft(); // asume Validate() vacío; no vuelve a validar
}
```

- [ ] **RED 1:** `SongEditorModelTests.BlankStartsEmpty` — `Blank()` tiene `Title == ""`, `Sections`/`Sequence` vacíos. Ejecutar y confirmar `CS0246` (la clase no existe).
- [ ] **GREEN 1:** implementar `Blank()` y las propiedades.
- [ ] **RED 2:** `FromRecordCopiesAllFields` — construir un `SongRecord` con metadata + 2 secciones (una con 2 diapositivas, otra con 1) + una `Sequence` que repite la primera sección, confirmar que `FromRecord` copia todo exactamente (título, cada campo opcional, cantidad y contenido de secciones/diapositivas, secuencia completa incluida la repetición), y que copia `Id`/`Revision` del record en `Id`/`ExpectedRevision`. Confirmar además que `Blank()` deja `Id`/`ExpectedRevision` en `null`.
- [ ] **GREEN 2:** implementar `FromRecord`.
- [ ] **RED 3:** `AddSectionAndAddSlideGenerateUniqueKeys` — dos llamadas a `AddSection` con el mismo label producen `Key` distintas; dos llamadas a `AddSlide` sobre la misma sección producen `Id` distintas.
- [ ] **GREEN 3:** implementar `AddSection`/`AddSlide` con `Guid.NewGuid().ToString()`.
- [ ] **RED 4:** `ValidateRejectsEmptyTitle` — `Blank()` con al menos una sección+diapositiva pero `Title == ""` → `Validate()` no vacío, contiene un mensaje sobre el título.
- [ ] **GREEN 4:** implementar el chequeo.
- [ ] **RED 5:** `ValidateRejectsNoSectionsOrEmptySections` — título válido pero cero secciones → error; título válido con una sección sin diapositivas → error también.
- [ ] **GREEN 5:** implementar el chequeo.
- [ ] **RED 6:** `ValidateRejectsSequenceReferencingUnknownSection` — `Sequence` con una clave que no está en `Sections` → error explícito (no una excepción sin mensaje).
- [ ] **GREEN 6:** implementar el chequeo.
- [ ] **RED 7:** `ValidateRejectsEmptySequence` — título+secciones válidas pero `Sequence` vacía → error (nada se reproduciría).
- [ ] **GREEN 7:** implementar el chequeo.
- [ ] **RED 8:** `ToDraftProducesEquivalentSongDraft` — sobre un modelo válido con metadata + 2 secciones + secuencia con repetición, confirmar que `ToDraft()` arma un `SongDraft` con esos mismos valores exactos (mismo orden de secciones y diapositivas, misma secuencia).
- [ ] **GREEN 8:** implementar `ToDraft`.
- [ ] Suite completa + commit (`feat: add the in-memory song editor model`).

## Task 2: ventana del editor — metadata y estructura

**Archivos:** crear `SongEditorWindow.xaml`/`.xaml.cs`.

Sin test automatizado (ventana WPF, mismo precedente que el resto de la UI de este repo — se verifica manualmente).

- [ ] Campos de metadata (`TextBox` para Título/Autor/Compositor/Editorial/Copyright/CCLI/Tonalidad, uno numérico simple para Año) bindeados directo a un `SongEditorModel` interno.
- [ ] Lista de secciones (`ListBox`, `Label`) con botones "+ Sección" (pide el label con un `InputBox`-equivalente simple — un `TextBox` en un pequeño diálogo propio, sin dependencia nueva), "Quitar sección", "Subir"/"Bajar".
- [ ] Al seleccionar una sección: lista de sus diapositivas (`ListBox`, primeras palabras del texto como preview) con botones "+ Diapositiva" (crea una vacía), "Quitar diapositiva", "Subir"/"Bajar", y un `TextBox` grande bindeado al texto de la diapositiva seleccionada.
- [ ] Prueba manual: crear 2 secciones con 2 diapositivas cada una, reordenar, editar texto, quitar una diapositiva, quitar una sección — confirmar que el estado en memoria queda consistente (sin excepciones, sin diapositivas huérfanas).
- [ ] Build Release + suite completa + commit (`feat: add the song editor window with metadata and structure`).

## Task 3: ventana del editor — secuencia

**Archivos:** modificar `SongEditorWindow.xaml`/`.xaml.cs`.

- [ ] Lista de secuencia (`ListBox` mostrando el `Label` de la sección en cada posición) + un `ComboBox`/lista de secciones existentes para elegir cuál agregar + botón "Agregar a la secuencia" (agrega su `Key` al final de `Sequence`) + "Quitar de la secuencia" (por posición seleccionada, no por clave — permite quitar una repetición específica) + "Subir"/"Bajar".
- [ ] Si se quita una sección de "Estructura" que todavía está referenciada en la secuencia, quitar también esas referencias de `Sequence` automáticamente (evita el estado inválido que rechaza `Validate()`).
- [ ] Prueba manual: armar una secuencia que repite una sección (Verso 1, Coro, Verso 2, Coro), reordenar, quitar una repetición puntual sin afectar la otra.
- [ ] Suite completa + commit (`feat: add the sequence editor to the song editor window`).

## Task 4: conectar todo en MainWindow

**Archivos:** modificar `MainWindow.xaml`/`.xaml.cs`.

- [ ] Botón "Nueva canción…" en la pestaña Canciones → abre `SongEditorWindow` con `SongEditorModel.Blank()`.
- [ ] Botón "Editar" (habilitado sólo con una canción seleccionada en `SongResultsListBox`) → abre `SongEditorWindow` con `SongEditorModel.FromRecord(record)`.
- [ ] Botón "Guardar" en la ventana: `model.Validate()` → si hay errores, `MessageBox` listándolos, no cierra la ventana. Si es válido: `model.ToDraft()` → si `model.Id is null`, `_songLibrary.Create(draft)`; si no, `_songLibrary.Update(model.Id.Value, model.ExpectedRevision!.Value, draft)` (capturar `ConcurrencyException` — ya existe, misma clase que usa el resto de `SongLibrary` — y mostrar un `MessageBox` explicando que la canción cambió desde que se abrió el editor, sin guardar) → cierra la ventana con éxito.
- [ ] Botón "Eliminar canción" (sólo visible/habilitado cuando `model.Id is not null`, nunca al crear una nueva): confirmación (`MessageBox` Sí/No) → `_songLibrary.Delete(model.Id.Value)` → cierra la ventana.
- [ ] Botón "Cancelar": cierra sin guardar nada.
- [ ] Al volver de guardar o eliminar con éxito: `SearchSongs()` para refrescar la lista.
- [ ] Prueba manual completa: crear una canción nueva de punta a punta, verla en la lista, cargarla en una lista de presentación, editarla (cambiar letra), confirmar que una lista de presentación ya cargada con la versión vieja no cambia (la garantía de la sección 3 del diseño), eliminarla y confirmar que desaparece de la lista.
- [ ] Build Release + suite completa + `git diff --check` + commit (`feat: wire the song editor into MainWindow`).

## Revisión independiente después de cada tarea

Mismo patrón que las etapas anteriores: RED/GREEN real, build Release + suite completa + `git diff --check`/`git status --short` con resultado exacto, commit local sin `push`, después de cada task.

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que `SongEditorWindow` no tiene ningún campo ni control de fondo/tema/transición.
- [ ] Confirmar que `Validate()` rechaza toda `Sequence` con una clave que no está en `Sections`.
- [ ] Confirmar que guardar una edición no altera un `PresentationItemSnapshot` ya cargado en `PresentationSession` (prueba manual de la Task 4).
- [ ] Confirmar que todos los commits son locales y no hay `push`.
