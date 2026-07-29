# Rediseño visual (tema + categorías + acciones chicas) — plan

> **Para trabajadores agénticos:** SUB-SKILL OBLIGATORIA: usar `superpowers:executing-plans` para ejecutar este plan tarea por tarea. Aplicar `superpowers:test-driven-development` en cada cambio de comportamiento y `superpowers:verification-before-completion` antes de declarar terminada la etapa.

**Goal:** tema oscuro + categorías de canciones + limpiar texto/fondo independientes + miniaturas de medios + reordenar el panel izquierdo. NO incluye el espejo en vivo ni la grilla de diapositivas por sección (etapa aparte).

**Depende de:** `docs/superpowers/specs/2026-07-29-ui-refresh-design.md` (aprobado 2026-07-29).

**Global Constraints:** sin dependencias nuevas (miniaturas de imagen vía `BitmapImage`/`DecodePixelWidth`, nativo de WPF — nada de `System.Drawing.Common`). Ningún cambio a `BackgroundPlayer`/`BackgroundSlot`/`TransitionFrame`/`StageOutputWindow`. "Limpiar fondo" nunca pausa el video (a diferencia de Blackout). Toda columna nueva se agrega con el patrón `EnsureColumn` (sección 3 del diseño), nunca reescribiendo el DDL existente.

---

## Task 1: infraestructura de tema oscuro

**Archivos:** crear `Themes/DarkTheme.xaml`, modificar `App.xaml`.

- [ ] `Themes/DarkTheme.xaml`: `ResourceDictionary` con brushes con nombre (`BackgroundBrush`, `SurfaceBrush`, `AccentBrush`, `TextPrimaryBrush`, `TextSecondaryBrush`, `DangerBrush` para el botón de Blackout) y `Style` implícitos (`TargetType`, sin `x:Key`) para `Window`, `Button`, `TextBox`, `ListBox`/`ListBoxItem`, `ComboBox`, `TabControl`/`TabItem`.
- [ ] `App.xaml`: fusionar `Themes/DarkTheme.xaml` en `Application.Resources/MergedDictionaries`.
- [ ] Sin test automatizado (recursos visuales, sin lógica). Prueba manual: `dotnet run`, confirmar que `MainWindow` aparece con el tema oscuro aplicado a todos los controles existentes, sin ningún control "roto" (texto invisible por color, etc.).
- [ ] Build Release + suite completa (sin regresiones) + commit (`feat: add the dark theme resource dictionary`).

## Task 2: categorías de canciones

**Archivos:** modificar `Library/LibraryDatabase.cs`, `SongDraft.cs`, `SongRecord.cs` (si existe como archivo separado — confirmar), `SongLibrary.cs`, `SongEditorModel.cs`, `SongEditorWindow.xaml`/`.xaml.cs`, `MainWindow.xaml`/`.xaml.cs`; tests en `tests/Renuevo.Presenter.Tests/Library/`.

- [ ] **RED 1:** `LibraryDatabaseTests.EnsureColumnAddsMissingColumnAndIsIdempotent` — abrir una `LibraryDatabase` (crea `songs` sin `category` la primera vez por el DDL existente), confirmar vía `PRAGMA table_info(songs)` que `category` existe después de construir el objeto; volver a abrir la misma base (segunda instancia sobre el mismo archivo) y confirmar que no lanza (columna ya existe, no reintenta agregarla). Fallo esperado inicial: `category` no existe / excepción de columna duplicada si se intentara sin el guard.
- [ ] **GREEN 1:** implementar `EnsureColumn` (sección 3 del diseño) y llamarla para `songs.category TEXT NULL`.
- [ ] **RED 2:** `SongLibraryTests.CreateAndFindRoundTripCategory` — `SongDraft` con `Category = "Alabanzas"`, confirmar que `Find` lo devuelve igual; `Category = null` también debe funcionar (sin categoría).
- [ ] **GREEN 2:** agregar `Category` a `SongDraft`/`SongRecord`, persistir/leer en `Create`/`Update`/`Find` (mismo patrón que `Ccli`/`Author`, opcional).
- [ ] **RED 2b:** `SongLibraryTests.SearchIncludesCategory` — `SongSummary` (`Library/SongSummary.cs`, hoy sólo `Id`/`Title`) no expone `Category`; agregarlo obliga a este test a fallar por `CS1061` hasta que se agregue. Confirmar que `Search(null)` devuelve el `Category` correcto para una canción creada con categoría y `null` para una sin categoría — sin esto, `MainWindow` (más abajo) tendría que llamar `Find` por cada resultado sólo para agrupar, un N+1 innecesario.
- [ ] **GREEN 2b:** agregar `Category` a `SongSummary`, ampliar el `SELECT` de `Search` para incluirlo.
- [ ] **RED 3:** `SongEditorModelTests.FromRecordAndToDraftRoundTripCategory` — mismo patrón que los demás campos opcionales ya probados en `SongEditorModelTests`.
- [ ] **GREEN 3:** agregar `Category` a `SongEditorModel`, `FromRecord`, `ToDraft`.
- [ ] UI (sin test automatizado): `TextBox` de Categoría en `SongEditorWindow`, con el mismo `SaveMetadataFields()`/`NullIfEmpty` ya existente. En `MainWindow`, agrupar `SongResultsListBox` por `Category` (LINQ `GroupBy` en memoria sobre lo que ya devuelve `SearchSongs()`), mostrando "Sin categoría" para `null`, con las categorías colapsables (`Expander` de WPF, nativo, sin dependencia nueva).
- [ ] Prueba manual: asignar categoría a una canción existente, confirmar que aparece agrupada correctamente; dejar una sin categoría y confirmar que cae en "Sin categoría".
- [ ] Suite completa + commit (`feat: add song categories`).

## Task 3: limpiar texto / limpiar fondo

**Archivos:** modificar `Presentation/PresentationSession.cs`, `Outputs/PublicOutputWindow.xaml`/`.xaml.cs`, `MainWindow.xaml`/`.xaml.cs`; test en `tests/Renuevo.Presenter.Tests/Presentation/`.

- [ ] **RED 1:** `PresentationSessionTests.SetPublicTextClearedTogglesIndependentlyFromBackgroundAndBlackout` — confirmar que `SetPublicTextCleared(true)` no cambia `IsPublicBackgroundCleared` ni `IsPublicBlackout`, dispara `PropertyChanged` sólo para `IsPublicTextCleared`, y viceversa para `SetPublicBackgroundCleared`.
- [ ] **GREEN 1:** agregar las dos propiedades + setters, mismo patrón que `SetPublicBlackout` ya existente.
- [ ] UI (sin test automatizado): en `PublicOutputWindow`, separar la capa de texto y la capa de fondo en sus propios `Visibility` bindeados a `IsPublicTextCleared`/`IsPublicBackgroundCleared` respectivamente (negados), sin tocar `BlackoutLayer` existente ni pausar/reanudar el `BackgroundPlayer` desde estos dos toggles nuevos. En `MainWindow`, botones "Limpiar texto"/"Limpiar fondo" en la barra superior, junto al de Blackout.
- [ ] Prueba manual: con fondo reproduciéndose y texto visible, probar "Limpiar texto" (el fondo sigue moviéndose, el texto desaparece), "Limpiar fondo" (el texto sigue, el fondo desaparece pero el audio/reproducción no se interrumpe — confirmar que al desactivar "Limpiar fondo" el video sigue en el punto esperado, no reinicia desde cero), y Blackout normal (sigue pausando como siempre).
- [ ] Suite completa + commit (`feat: add independent clear-text and clear-background actions`).

## Task 4: miniaturas de medios

**Archivos:** modificar `Library/LibraryDatabase.cs`, `MediaRecord.cs`, `MediaLibrary.cs`, `Ffmpeg/MediaNormalizationQueue.cs`, `MainWindow.xaml`/`.xaml.cs`; tests en `tests/Renuevo.Presenter.Tests/Ffmpeg/` y `Library/`.

- [ ] **RED 1:** `LibraryDatabaseTests` (extender el test de la Task 2 o uno nuevo) — confirmar `EnsureColumn` también agrega `media.thumbnail_path TEXT NULL`.
- [ ] **GREEN 1:** agregar la llamada.
- [ ] **RED 2:** `MediaLibraryTests.CompleteMasterJobAcceptsOptionalThumbnailPath` — `CompleteMasterJob` (extender su firma con un parámetro `string? thumbnailPath` opcional, o agregar un método `SetThumbnail(mediaId, path)` separado — decidir cuál encaja mejor revisando la firma actual antes de tocarla) persiste el path; `Find` lo devuelve.
- [ ] **GREEN 2:** implementar.
- [ ] **RED 3:** `MediaNormalizationQueueTests.GeneratesVideoThumbnailAfterMasterCompletes` — con el mismo patrón de `ffmpegExecutablePath` de prueba ya usado en la etapa 3 (`cmd.exe` simulando éxito), confirmar que se invoca un segundo comando de FFmpeg para el thumbnail después de completar el máster, y que una falla en ese paso específico NO revierte ni falla el job de máster (el medio queda `ready` sin miniatura).
- [ ] **GREEN 3:** implementar la generación de thumbnail para video como paso adicional best-effort después de `CompleteMasterJob`.
- [ ] Para imágenes (si `MediaImporter`/la cola ya diferencian imagen de video — confirmar antes de asumir): generar la miniatura con `BitmapImage`/`DecodePixelWidth=320` + `JpegBitmapEncoder`, sin FFmpeg.
- [ ] UI: `MediaListBox` en `MainWindow` muestra la miniatura (`Image` bindeado al `ThumbnailPath`, o un ícono genérico si es `null`) en vez de sólo texto.
- [ ] Prueba manual: importar un video real y una imagen real, confirmar que ambas miniaturas se generan y se ven en la lista.
- [ ] Suite completa + build Release + `git diff --check` + commit (`feat: generate and display real media thumbnails`).

## Task 5: reorganizar el panel izquierdo

**Archivos:** modificar `MainWindow.xaml`/`.xaml.cs`.

- [ ] Reordenar visualmente: "Lista del servicio" (la actual "Lista de presentación", renombrada en la UI, sin renombrar la clase/tabla `PlaylistLibrary` — es sólo el texto visible) arriba; debajo, "Biblioteca" con el buscador y el agrupado por categoría de la Task 2. La Biblia queda en su propia pestaña/sección aparte, mismo tema visual, sin fusionarse al árbol de categorías (decisión de la sección 2 del diseño).
- [ ] Sin cambios de comportamiento, sólo de disposición visual — no debería requerir tests nuevos más allá de una compilación limpia.
- [ ] Prueba manual completa de humo: recorrer todas las funciones existentes (buscar canción, cargar, editar, importar FreeShow/Biblia/medios, listas de presentación, blackout, limpiar texto/fondo, perfiles de reproducción) para confirmar que nada se rompió con el reacomodo visual.
- [ ] Build Release + suite completa + `git diff --check` + commit (`feat: reorganize the MainWindow left panel around the service list and categorized library`).

## Task 6: corregir layout no responsivo al maximizar

**Motivo:** ver sección 8 de `docs/superpowers/specs/2026-07-29-ui-refresh-design.md`. La Task 33/5 se probó sólo al tamaño por defecto de la ventana; al maximizar, varias listas no crecen y "Cola multimedia" queda embebida en la columna derecha en vez de ser una tira horizontal de ancho completo.

**Archivos:** modificar `MainWindow.xaml` (sin cambios de código en `.xaml.cs` salvo que el `ItemsPanel` de `MediaListBox` necesite ajustarse de vertical a horizontal).

- [x] Reemplazar `PlaylistItemsListBox Height="110"` (fijo) por una fila `Height="*"` dentro de un `Grid` en el panel izquierdo (en vez del `StackPanel` actual), con `MinHeight` razonable (ej. 80) para que no colapse en ventanas chicas.
- [x] Sacar "Cola multimedia" (`MediaListBox`) de la columna derecha y moverla a una fila nueva de ancho completo (`Grid.Row` propio, `Grid.ColumnSpan="2"`) entre el contenido de las dos columnas y la barra de Anterior/Siguiente — más fiel al mockup original. Cambiar su `ItemsPanel` a `StackPanel Orientation="Horizontal"` (o `WrapPanel`) para que se vea como tira horizontal, con `MaxHeight` moderada (ej. 140) ya que ahora el ancho crece, no el alto.
- [x] Revisar si la columna derecha necesita perder su `ScrollViewer`/`StackPanel` a favor de un `Grid` con filas `Auto`/`*` para que las secciones (Actual/Siguiente, Fondo de video, perfiles, Salidas, métricas) usen mejor el espacio vertical extra al maximizar — sólo si al probar se ve necesario, sin sobre-ingeniería. Revisado con capturas reales: no hay contenido cortado ni listas con espacio desperdiciado; el espacio libre remanente en esa columna al maximizar son etiquetas/valores sueltos, no una lista, así que no se tocó (evitar sobre-ingeniería).
- [x] Sin test automatizado (layout visual). Prueba manual **obligatoria en dos tamaños**: (1) tamaño por defecto (900×820) y (2) ventana maximizada — capturas de pantalla de ambos, confirmando que ninguna lista queda con espacio vacío desperdiciado ni contenido cortado en ninguno de los dos tamaños. Esta vez no alcanza con probar un solo tamaño.
- [x] Build Release + suite completa + `git diff --check` + commit (`fix: make the MainWindow layout scale correctly at any window size, including maximized`).

## Revisión independiente después de cada tarea

Mismo patrón de siempre: RED/GREEN real, build Release + suite completa + `git diff --check`/`git status --short` con resultado exacto, commit local sin `push`, después de cada task.

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que ningún cambio de esta etapa toca `BackgroundPlayer`, `BackgroundSlot`, `TransitionFrame` ni `StageOutputWindow`.
- [ ] Confirmar que "Limpiar fondo" nunca pausa ni reinicia la reproducción del video (a diferencia de Blackout).
- [ ] Confirmar que `EnsureColumn` es idempotente (abrir la base dos veces no falla).
- [ ] Confirmar que no se agregó ninguna dependencia NuGet nueva.
- [ ] Confirmar que todos los commits son locales y no hay `push`.
