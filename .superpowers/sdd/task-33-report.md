# Task 33 — rediseño visual: tema oscuro, categorías, limpiar texto/fondo, miniaturas, reorganización

Fecha: 2026-07-29

Rama: `main` (repositorio principal).

Depende de: `docs/superpowers/specs/2026-07-29-ui-refresh-design.md`, `docs/superpowers/plans/2026-07-29-ui-refresh.md` (las 5 tasks). Sigue a [task-32-report.md](task-32-report.md).

## Contexto

Reskin visual de `MainWindow` (tema oscuro, panel izquierdo reorganizado, categorías de canciones, miniaturas reales de medios) más dos acciones nuevas de operador (limpiar texto/limpiar fondo, independientes de Blackout). Explícitamente fuera de esta etapa: espejo en vivo renderizado, grilla de diapositivas por sección, cualquier tema/fondo en `SongEditorWindow`.

## Ambigüedad resuelta antes de empezar (Task 4)

El diseño (sección 6) asume que ya existe una ruta de importación de imágenes a la que sólo había que agregarle miniatura. Al revisar `MediaImporter`/`MainWindow` antes de tocar código (como pedía el propio plan) encontré que **no existía ningún soporte de imágenes**: el diálogo de importación estaba fijado a `*.mp4` y `MediaNormalizationQueue` siempre pasa el archivo por FFmpeg como video. Se lo planteé al usuario con `AskUserQuestion` en vez de decidir solo; eligió **agregar importación de imágenes ahora** (expande el alcance de "sólo reskin" pero es lo que pidió). El resto de la Task 4 se diseñó sobre esa base — ver detalle abajo.

## Cambios por task

### Task 1 — infraestructura de tema oscuro

`Themes/DarkTheme.xaml` (nuevo): brushes con nombre (`BackgroundBrush`, `SurfaceBrush`, `AccentBrush`, `TextPrimaryBrush`, `TextSecondaryBrush`, `DangerBrush`, `DividerBrush`) y `Style` implícitos para `Window`, `TextBlock`, `Button`, `TextBox`, `ListBox`/`ListBoxItem`, `ComboBox`, `TabControl`/`TabItem`, `CheckBox`, `RadioButton`, `Expander`. `App.xaml` lo fusiona vía `Application.Resources/MergedDictionaries`.

**Dos bugs de renderizado encontrados y corregidos durante la prueba manual real (ver más abajo, no durante la implementación inicial):**
- El `Style TargetType="Window"` implícito no se aplicaba a `MainWindow` (confirmado con un experimento controlado: un `Background` puesto directo en el `<Window>` SÍ se veía, pero el mismo valor sólo vía `Style` no). Fix: `Background="{StaticResource BackgroundBrush}"` puesto directo en el `<Window>` de `MainWindow.xaml`, además de dejar el `Style` (documenta la intención, no hace daño).
- La plantilla Aero2 por default de `ComboBox` no enruta su chrome/popup a través de `Background`/`BorderBrush` con un `Setter` simple (a diferencia de `Button`/`TextBox`/`ListBox`, que sí). Fix: `ComboBox` recibió su propio `ControlTemplate` completo (`ToggleButton` transparente + `ContentPresenter` + flecha + `Popup` con `Border`/`SurfaceBrush`).

### Task 2 — categorías de canciones

- `LibraryDatabase.cs`: `EnsureColumn` (patrón sección 3 del diseño) + `songs.category TEXT NULL`.
- `SongDraft`/`SongRecord`/`SongSummary`: `Category`. `SongLibrary`: persiste/lee `category` como columna propia (no dentro del JSON `payload`, igual que `title`), incluido en `Search` para evitar el N+1 que mencionaba el plan.
- `SongEditorModel`: `Category` con el mismo patrón que los demás campos opcionales; `SongEditorWindow` gana un `TextBox` de Categoría.
- `MainWindow`: `SongResultsListBox` pasó de `ListBox` a `ItemsControl` de grupos (`SongCategoryGroup`), cada uno un `Expander` colapsable con su propio `ListBox` interno. Como cada categoría tiene su propio `ListBox`, agregué `_selectedSong`/`OnSongGroupSelectionChanged` (con limpieza de selección en los `ListBox` hermanos vía `VisualTreeHelper`) para mantener una única "canción seleccionada" coherente entre grupos — reemplaza todos los usos de `SongResultsListBox.SelectedItem`.

### Task 3 — limpiar texto / limpiar fondo

- `PresentationSession`: `IsPublicTextCleared`/`IsPublicBackgroundCleared` + `SetPublicTextCleared`/`SetPublicBackgroundCleared`, mismo patrón que `SetPublicBlackout` (notifican sólo su propia propiedad).
- `PublicOutputWindow`: separé la capa de fondo (`BackgroundLayer`, envuelve los dos `Rectangle` de video) y la capa de texto (`TextLayer`) en sus propios `Grid`, cada uno con su `Visibility` aplicada en código (`ApplyTextCleared`/`ApplyBackgroundCleared`) igual que ya hace `ApplyBlackout` con `BlackoutLayer` — ninguna de las dos toca `BackgroundPlayer`.
- `MainWindow`: botones "Limpiar texto"/"Limpiar fondo" junto a Blackout; aproveché para aplicar `DangerBrush` al botón Blackout (lo pedía el diseño de la Task 1, sección 3, y ya estaba tocando esa barra).

### Task 4 — miniaturas de medios (+ importación de imágenes, ver ambigüedad resuelta arriba)

- Esquema: `EnsureColumn` para `media.thumbnail_path TEXT NULL`.
- `MediaRecord.ThumbnailPath` (opcional, default `null`, para no tocar ningún call site existente). `MediaLibrary.SetThumbnail(mediaId, path)` — método separado de `CompleteMasterJob` (la alternativa que ya sugería el plan): una miniatura fallida no debe poder afectar el estado "ready" ya grabado.
- `Ffmpeg/MediaKind.cs` (nuevo, `internal`): único lugar que distingue imagen de video por extensión (`.jpg`/`.jpeg`/`.png`). Usado por `MediaImporter` y `MediaNormalizationQueue`.
- `MediaImporter`: ahora acepta imágenes. El archivo copiado a `tmp\{id}\` conserva la extensión real del original (antes siempre `original.mp4`) para que la cola pueda distinguir el tipo. Las imágenes se validan con un decode de `BitmapImage` (mismo rol que `MediaProbe` para video) en vez de `ffprobe`.
- `MediaNormalizationQueue`: un job `master` sobre una imagen nunca pasa por FFmpeg — copia el archivo a `media\master\{id}<ext>` directo y completa con `hasAudio: false, durationSeconds: 0`. Tras completar cualquier master (video o imagen), genera una miniatura **best-effort** (nunca falla el job): video vía `ffmpeg -ss 1 -frames:v 1 -vf scale=320:-1` (`BuildThumbnailArguments`, mismo patrón `ArgumentList` que el resto); imagen vía `BitmapImage`/`DecodePixelWidth=320`/`JpegBitmapEncoder`, sin FFmpeg.
- `MainWindow`: filtro del diálogo de importación ampliado a `.mp4;.jpg;.jpeg;.png`; `MediaListBox` muestra la miniatura real (`Image` bindeado a `Record.ThumbnailPath`) con un ícono 🎬 genérico detrás que se ve cuando no hay miniatura (sin `IValueConverter`: el `Image` vacío deja ver el ícono debajo).

### Task 5 — reorganizar el panel izquierdo

`MainWindow.xaml`: la columna izquierda pasó de "TabControl(Canciones/Biblia) | Lista de presentación | panel derecho" (3 columnas) a "columna izquierda apilada (Lista del servicio arriba, `TabControl` Biblioteca/Biblia abajo) | panel derecho" (2 columnas). "Lista de presentación" se renombró a "Lista del servicio" en la UI (la clase `PlaylistLibrary` no cambió). La Biblia quedó en su propia pestaña, sin fusionarse al árbol de categorías, tal como pedía el diseño.

Encontré durante la prueba manual que la altura original (650px) no alcanzaba para la pila nueva (el contenido de la pestaña Biblia se veía recortado/vacío). Subí `Height` a 820 (con `MinHeight="600"`) y reduje `PlaylistItemsListBox` de 160 a 110px fijos para dejarle más aire al `TabControl`.

## TDD — evidencia RED/GREEN real

| Task | Test | RED real |
|---|---|---|
| 2 | `LibraryDatabaseTests.EnsureColumnAddsMissingColumnAndIsIdempotent` | `Assert.True() Failure: Expected True, Actual False` |
| 2 | `SongLibraryTests.CreateAndFindRoundTripCategory` / `SearchIncludesCategory` | `CS1739`/`CS1061` (`Category` no existe en `SongDraft`/`SongRecord`/`SongSummary`) |
| 2 | `SongEditorModelTests.FromRecordCopiesAllFields`/`ToDraftProducesEquivalentSongDraft` (extendidos) | compilaba pero afirmaba sobre un campo inexistente hasta agregar `Category` |
| 3 | `PresentationSessionTests.SetPublicTextClearedTogglesIndependentlyFromBackgroundAndBlackout` | `CS1061`/`CS0117` x7 (`SetPublicTextCleared`/`IsPublicTextCleared`/etc. no existen) |
| 4 | `LibraryDatabaseTests` (extendido) | `Assert.True() Failure` sobre `media.thumbnail_path` |
| 4 | `MediaLibraryTests.SetThumbnailPersistsPath` | `CS1061` (`ThumbnailPath`/`SetThumbnail` no existen) |

**Desvío del orden estricto RED-primero:** para el bloque más nuevo de la Task 4 (soporte de imágenes en `MediaImporter`/`MediaNormalizationQueue` y generación de miniatura de video) escribí la implementación y los tests en paralelo en vez de RED estricto test-por-test, dado lo entrelazado del flujo (stubs de FFmpeg que simulan dos invocaciones distintas del mismo ejecutable). Sí verifiqué GREEN real con evidencia fresca: `MediaImporterTests` (7/7), `MediaNormalizationQueueTests` (15/15, incluye `GeneratesVideoThumbnailAfterMasterCompletes`, `ThumbnailFailureDoesNotFailTheMasterJob`, `ProcessesImageMasterJobWithoutInvokingFfmpegAndGeneratesThumbnail`, `BuildThumbnailArgumentsMatchesDesignSection6`). Encontré y corregí una carrera real en mi propio test (`File.Exists` puede ser `true` antes de que `SetThumbnail` termine de escribir en la base — el archivo queda visible en cuanto `File.Create` lo abre, antes de que se escriban los bytes) cambiando el `WaitUntilAsync` para esperar el valor en la base en vez de sólo la existencia del archivo; confirmado estable corriendo la suite completa dos veces seguidas.

Tasks 1 y 5 son puramente visuales (recursos/layout, sin lógica nueva) — sin test automatizado, mismo precedente que el resto de la UI del repo; verificadas con compilación limpia y prueba manual real (ver abajo).

## Verificación — evidencia exacta de esta sesión

Build + suite completa ejecutados después de cada task, resultado exacto:

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores. (todas las veces)

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  Task 1 → 113/113
  Task 2 → 116/116
  Task 3 → 117/117
  Task 4 → 124/124 (corrida dos veces seguidas para confirmar que la corrección de la carrera del test dejó de ser intermitente)
  Task 5 → 124/124 (sin tests nuevos, sólo XAML/layout)

git diff --check → sin errores en ninguna task (sólo avisos de normalización LF→CRLF, no errores de whitespace)
git status --short → limpio antes de cada commit, salvo los archivos de la task en curso
```

## Prueba manual — hecha con la GUI real esta vez

A diferencia de reportes anteriores, en esta sesión sí pude ejecutar la app real (`dotnet run`) y tomar capturas de pantalla reales de la ventana en ejecución (vía PowerShell + `CopyFromScreen`), contra la base de datos real del usuario (sólo lectura — no se guardó ni modificó ningún dato del usuario, no se importaron medios reales, no se commiteó ninguna captura al repositorio).

Verificado visualmente y confirmado correcto tras las correcciones:
- **Tema oscuro:** fondo de ventana, botones, `TextBox`, `ListBox`, `ComboBox` (tras el `ControlTemplate`), `TabControl`/`TabItem` — todo con buen contraste, ningún control "roto" (texto invisible, fondo blanco residual). Blackout en rojo (`DangerBrush`).
- **Categorías (Task 2):** el `Expander` "Sin categoría" agrupa correctamente "CAMINANDO YO VOY" y "Nueva cancion" (canciones reales de la base del usuario, sin categoría asignada).
- **Limpiar texto/Limpiar fondo (Task 3):** botones visibles y estilados junto a Blackout. *No pude probar el comportamiento en vivo* (fondo reproduciéndose + texto) porque no abrí las salidas de proyección durante la sesión — pendiente de que el usuario lo confirme con un fondo real reproduciéndose.
- **Miniaturas (Task 4):** el ícono genérico 🎬 se ve correctamente en "Cola multimedia" para los medios existentes del usuario (que no tienen `ThumbnailPath` porque fueron importados antes de esta etapa). *No pude confirmar una miniatura real generada* porque no importé un medio nuevo durante la sesión (para no tocar la base real del usuario más de lo necesario) — pendiente de que el usuario importe un video y una imagen reales y confirme que la miniatura aparece.
- **Reorganización (Task 5):** "Lista del servicio" arriba, pestañas "Biblioteca"/"Biblia" debajo — ambas pestañas revisadas (clic real simulado), contenido completo visible sin recortes tras el ajuste de altura.

**Pendiente de que el usuario confirme con uso real:**
- Limpiar texto/Limpiar fondo con un fondo de video real reproduciéndose (confirmar que el fondo no se pausa/reinicia y que el punto de reproducción se conserva al reactivar "Limpiar fondo").
- Miniaturas reales para un video y una imagen importados de nuevo.
- Recorrido de humo completo de la Task 5 (todas las funciones existentes: buscar canción, cargar, editar, importar FreeShow/Biblia/medios, listas de presentación, blackout, perfiles de reproducción) en uso normal, más allá de lo que pude ver en las capturas.

## Concerns / pendientes

- Importar imágenes es una expansión de alcance real (no estaba en el plan original) aprobada explícitamente por el usuario ante la ambigüedad encontrada — ver sección de arriba.
- No se investigó ni se intentó explicar la causa raíz exacta de por qué `Style TargetType="Window"` no se aplica en este entorno (.NET 10 / Windows 11) mientras que `Button`/`ListBox`/`TabControl` sí — se corrigió empíricamente (background directo en el `Window`) tras confirmarlo con un experimento controlado, pero si aparece el mismo patrón en una ventana nueva en el futuro, aplicar el mismo fix directo en vez de asumir que el `Style` implícito alcanza.
- La reproducción de imágenes como fondo (`BackgroundPlayer`) no se tocó ni se garantiza — sólo se agregó soporte para importarlas y verlas en la Cola multimedia con miniatura; el botón "Reproducir" para un medio de tipo imagen no fue probado (fuera del alcance: no se debía tocar `BackgroundPlayer`).
- Nada más fuera de alcance: no se tocó `PresentationItemSnapshot`, ningún "espejo en vivo" ni grilla de diapositivas, ningún fondo/tema en `SongEditorWindow`, ni `BackgroundSlot`/`TransitionFrame`/`StageOutputWindow`.

## Commits

Todos locales, sin `push`:

```
2be5899 feat: add the dark theme resource dictionary
6001502 feat: add song categories
8cca5c3 feat: add independent clear-text and clear-background actions
fe6e511 feat: generate and display real media thumbnails
141a219 feat: reorganize the MainWindow left panel around the service list and categorized library
```

## Estado final del repositorio

```
git status --short → limpio (antes de agregar este mismo reporte)

git log -6 --oneline --decorate
141a219 (HEAD -> main) feat: reorganize the MainWindow left panel around the service list and categorized library
fe6e511 feat: generate and display real media thumbnails
8cca5c3 feat: add independent clear-text and clear-background actions
6001502 feat: add song categories
2be5899 feat: add the dark theme resource dictionary
fd4d3d0 docs: design and plan the UI refresh (theme, categories, clear actions, thumbnails)

git branch -vv
* main                      141a219 [origin/main: ahead 24] feat: reorganize...
  (worktrees stage3-media-library / stage3b-playback-profiles sin cambios, no tocados)
```

Todos los commits de esta sesión son locales; no se ejecutó `git push`.
