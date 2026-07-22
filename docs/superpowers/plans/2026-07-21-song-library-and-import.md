# Biblioteca de canciones, listas e importadores — plan de implementación

> **Para trabajadores agénticos:** SUB-SKILL OBLIGATORIA: usar `superpowers:executing-plans` para ejecutar este plan tarea por tarea. Aplicar `superpowers:test-driven-development` en cada cambio de comportamiento y `superpowers:verification-before-completion` antes de declarar terminada la etapa.

**Goal:** Persistir canciones y listas en SQLite con CRUD completo, importar desde FreeShow y Biblias XML, y poder cargar cualquier canción o versículo en la `PresentationSession` existente sin modificar su contrato.

**Depende de:** `docs/superpowers/specs/2026-07-21-song-library-design.md` (aprobado el 2026-07-21, incluida la sección 8 de layout y las decisiones de la sección 9).

**Architecture:** Namespaces nuevos `Renuevo.Presenter.Library` e `Renuevo.Presenter.Import.*` dentro del mismo proyecto `Renuevo.Presenter`. Sin interfaces, sin DI, sin ORM: `Microsoft.Data.Sqlite` directo con SQL parametrizado. `PresentationSession`, `PresentationItemSnapshot` y `SlideSnapshot` no cambian.

**Tech Stack:** C# 14, .NET 10, `Microsoft.Data.Sqlite`, `System.Text.Json`, `System.Xml`, `System.IO.Compression`, xUnit.

**Global Constraints:** No `git push`; no agregar dependencias fuera de `Microsoft.Data.Sqlite`; no crear tablas de secciones/diapositivas separadas (ver decisión de forma en el diseño); no reemplazo automático de duplicados; DTD y entidades externas deshabilitadas en todo parseo XML; ZIP validado contra path traversal antes de extraer; ninguna importación reemplaza silenciosamente una canción existente.

---

## Mapa de archivos

```text
src/Renuevo.Presenter/
├── Library/
│   ├── LibraryDatabase.cs
│   ├── SongRecord.cs
│   ├── SongDraft.cs
│   ├── SongSection.cs
│   ├── SongSummary.cs
│   ├── SongLibrary.cs
│   ├── ConcurrencyException.cs
│   ├── PlaylistRecord.cs
│   ├── PlaylistSummary.cs
│   ├── PlaylistItemRecord.cs
│   ├── PlaylistItemDraft.cs
│   ├── PlaylistLibrary.cs
│   ├── BibleVersionRecord.cs
│   ├── BibleVerseRecord.cs
│   ├── BibleLibrary.cs
│   └── PresentationSnapshotBuilder.cs
├── Import/
│   ├── FreeShow/
│   │   ├── FreeShowShowParser.cs
│   │   ├── FreeShowProjectParser.cs
│   │   └── FreeShowImportPreview.cs
│   └── Bibles/
│       └── BibleXmlParser.cs
tests/Renuevo.Presenter.Tests/
├── Library/
│   ├── SongLibraryTests.cs
│   ├── PlaylistLibraryTests.cs
│   ├── BibleLibraryTests.cs
│   └── PresentationSnapshotBuilderTests.cs
├── Import/
│   ├── FreeShow/
│   │   ├── FreeShowShowParserTests.cs
│   │   ├── FreeShowProjectParserTests.cs
│   │   └── FreeShowImportPreviewTests.cs
│   ├── Bibles/
│   │   └── BibleXmlParserTests.cs
│   └── fixtures/
│       ├── sample.show
│       ├── sample.project
│       ├── sample-project.zip
│       ├── valid-bible.xml
│       ├── malformed-bible.xml
│       └── dtd-bible.xml
```

Directory.Packages.props gana una única entrada nueva: `Microsoft.Data.Sqlite`. Ninguna otra dependencia de producción.

## Task 1: base SQLite y ciclo de vida de conexión

**Archivos:** crear `Library/LibraryDatabase.cs`; modificar `Directory.Packages.props`, `src/Renuevo.Presenter/Renuevo.Presenter.csproj`.

- [ ] Agregar `Microsoft.Data.Sqlite` a `Directory.Packages.props` y `<PackageReference>` sin versión al `.csproj` (versión centralizada, mismo patrón que xunit).
- [ ] Escribir test que falle: `LibraryDatabaseTests.CreatesSchemaOnFirstOpen` — abrir `LibraryDatabase` sobre un archivo temporal y verificar que las cinco tablas de la sección 3 del diseño existen (`sqlite_master`).
- [ ] Implementar `LibraryDatabase`: constructor recibe ruta de archivo, abre `SqliteConnection`, ejecuta `PRAGMA journal_mode=WAL` y el DDL completo con `CREATE TABLE IF NOT EXISTS`. Expone `SqliteConnection Connection` de solo lectura para las clases de `Library/*`. Implementa `IDisposable`.
- [ ] Verde + suite completa + commit local (`build: add SQLite library database`).

## Task 2: CRUD de canciones con concurrencia optimista

**Archivos:** crear `Library/SongRecord.cs`, `SongDraft.cs`, `SongSection.cs`, `SongSummary.cs`, `SongLibrary.cs`, `ConcurrencyException.cs`, `tests/.../SongLibraryTests.cs`.

- [ ] RED: tests para `Create` (asigna `Id`/`Revision=1`), `Find` (round-trip de todos los campos incluidas secciones/secuencia), `Search` (excluye `deleted_at`, filtra por título case-insensitive), `Update` con revisión correcta (incrementa `Revision`, persiste cambios), `Update` con revisión desalineada (lanza `ConcurrencyException`, no escribe — verificar con un `Find` posterior), `Delete` (no borra la fila, sólo `deleted_at`; `Search` ya no la lista pero `Find` sí la devuelve).
- [ ] GREEN: implementar los records y `SongLibrary` sobre `LibraryDatabase`. `payload` se serializa/deserializa con `System.Text.Json` (secciones + secuencia + metadatos que no tienen columna propia).
- [ ] Suite completa + commit (`feat: add song CRUD with optimistic concurrency`).

## Task 3: listas de presentación ordenadas

**Archivos:** crear `Library/PlaylistRecord.cs`, `PlaylistSummary.cs`, `PlaylistItemRecord.cs`, `PlaylistItemDraft.cs`, `PlaylistLibrary.cs`, `tests/.../PlaylistLibraryTests.cs`.

`PlaylistLibrary` expone `Create(string name)`, `List()` (excluye `deleted_at`, orden `updated_at` desc), `Find(Guid id)` (incluye `Items` ordenados por `position`), `AddItem(Guid playlistId, PlaylistItemDraft item)` (agrega al final), `RemoveItem(Guid playlistId, Guid itemId)`, `Reorder(Guid playlistId, IReadOnlyList<Guid> itemIdsInOrder)`, `Delete(Guid id)` (recuperable, igual que canciones) — ver sección 4 del diseño para las firmas completas.

- [ ] RED: `Create` asigna `Id`; `List` excluye borradas; `AddItem` agrega al final y devuelve `Position` correcto; agregar dos ítems (uno tipo `song`, uno tipo `bible_verse`) y confirmar que `Find` los devuelve en `position` ascendente con su `ItemType`/`ItemRef` intactos; `Reorder` cambia el orden sin duplicar ni perder filas; `RemoveItem` saca un ítem sin tocar la posición relativa de los demás; `Delete` es recuperable (no borra la fila, `List` ya no la lista pero `Find` sigue devolviéndola).
- [ ] GREEN: implementar `PlaylistLibrary` sobre `LibraryDatabase` (mismo patrón que `SongLibrary`: reutilizar `Connection`, sin segunda conexión). `item_ref` para canciones es el `Guid` de la canción como texto; para versículos, `"{versionId}/{book}/{chapter}/{verse}"`. No se resuelve el contenido referenciado aquí (eso es `PresentationSnapshotBuilder`, Task 6) — `PlaylistLibrary` sólo persiste y ordena referencias opacas.
- [ ] Suite completa + commit (`feat: add ordered presentation playlists`).

## Task 4: importador FreeShow

**Archivos:** crear `Import/FreeShow/*.cs`, fixtures, tests.

- [ ] RED: `FreeShowShowParserTests` con un `.show` fixture real (grupos, letras, orden) → `SongDraft` esperado.
- [ ] GREEN: `FreeShowShowParser` con `System.Text.Json`, ignorando estilos/overlays/acciones/transiciones.
- [ ] RED: `FreeShowProjectParserTests` con `.project` JSON directo y con ZIP (`sample-project.zip` conteniendo `data.json` válido, y un caso con una entrada `../../evil.txt` que debe rechazarse antes de extraer).
- [ ] GREEN: `FreeShowProjectParser`, validación de ruta normalizada dentro del destino temporal y límite de tamaño por entrada/total.
- [ ] RED: `FreeShowImportPreviewTests` — canción nueva → `New`; canción con mismo CCLI → `PossibleDuplicate`; canción con título normalizado igual (sin CCLI) → `PossibleDuplicate`; canción distinta → `New`.
- [ ] GREEN: `FreeShowImportPreview` consulta `SongLibrary.Search` y compara CCLI primero, título normalizado después.
- [ ] Suite completa + commit (`feat: add FreeShow show and project import`).

## Task 5: importador de Biblias XML

**Archivos:** crear `Import/Bibles/BibleXmlParser.cs`, fixtures, tests.

- [ ] RED: `BibleXmlParserTests` con `valid-bible.xml` (esquema Beblia mínimo, 1 libro/1 capítulo/2 versículos) → versión/abreviatura/lista de versículos correcta; `malformed-bible.xml` → excepción de parseo específica sin escribir nada; `dtd-bible.xml` (con `<!DOCTYPE ...>` declarado) → excepción explícita, nunca resuelve la entidad.
- [ ] GREEN: `BibleXmlParser` con `XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }`.
- [ ] RED en `Library/BibleLibraryTests.cs`: `BibleLibrary.Import` persiste versión + versículos en una transacción; una fila inválida a mitad de archivo no deja filas parciales.
- [ ] GREEN: `Library/BibleVersionRecord.cs`, `BibleVerseRecord.cs`, `BibleLibrary.cs`.
- [ ] Suite completa + commit (`feat: add Bible XML import with disabled DTD`).

## Task 6: puente hacia `PresentationSession`

**Archivos:** crear `Library/PresentationSnapshotBuilder.cs`, `tests/.../PresentationSnapshotBuilderTests.cs`.

- [ ] RED: `FromSong` con una canción cuya `Sequence` repite una sección (coro citado dos veces) → el `PresentationItemSnapshot` resultante repite esas diapositivas en el orden de `Sequence`, con `Revision` igual a `SongRecord.Revision`.
- [ ] RED: `FromVerse` con un versículo corto → una sola diapositiva; con un versículo que excede el tamaño mínimo configurado → dos diapositivas marcadas `1/2`/`2/2`, divididas por el signo de puntuación más cercano al centro; ambas conservan la misma referencia (libro/capítulo/versículo).
- [ ] GREEN: implementar `PresentationSnapshotBuilder` reutilizando `SlideSnapshot`/`PresentationItemSnapshot` sin modificarlos.
- [ ] RED (integración, sin mocks): un test que arma un `PresentationSession`, llama `session.Load(PresentationSnapshotBuilder.FromSong(record))` y verifica `session.Current`/`session.Next` igual que en `PresentationSessionTests` de la etapa 1 — confirma que no se rompió el contrato existente.
- [ ] GREEN si hiciera falta ajuste (no se espera ninguno).
- [ ] Suite completa + commit (`feat: build presentation snapshots from library records`).

## Task 7: rediseño de `MainWindow` a tres columnas (sólo layout)

**Archivos:** modificar `MainWindow.xaml`. `MainWindow.xaml.cs` no cambia lógica, sólo referencias `x:Name` si alguna se reubica.

Tarea de layout puro: mover los controles existentes (combos de pantalla, "Abrir salidas", estado de salidas, Anterior/Siguiente/Blackout, selector MP4, Compatible/Suave, mute/volumen, actual/siguiente, atajos, métricas/Copiar) a la estructura de la sección 8 del diseño: barra superior, columna derecha (preview/estado/fondo/métricas), barra inferior, dejando las columnas izquierda y central vacías con un `TextBlock` placeholder temporal. Ningún `Click`/`SelectionChanged`/binding existente cambia de handler.

- [ ] Mover controles según la sección 8, conservando cada `x:Name` y cada evento tal cual están hoy en `MainWindow.xaml.cs`.
- [ ] Build + suite completa (los tests no tocan XAML de `MainWindow`, deben seguir en 23/23 sin cambios) + prueba manual: `dotnet run`, confirmar que abrir salidas, navegar, blackout, elegir MP4 y copiar métricas funcionan igual que antes de mover los controles.
- [ ] Commit (`refactor: lay out MainWindow in three columns`).

## Task 8: columna izquierda — pestaña Canciones

**Archivos:** modificar `MainWindow.xaml`, `MainWindow.xaml.cs`, `App.xaml.cs`.

- [ ] `App.OnStartup` construye `LibraryDatabase`/`SongLibrary`/`PlaylistLibrary`/`BibleLibrary` una sola vez (misma vida que `Session`) y los expone como propiedades de `App`, igual patrón que `Session`.
- [ ] Agregar `TabControl` con pestaña "Canciones": `TextBox` de búsqueda con `DispatcherTimer` de debounce (~250 ms) que llama `SongLibrary.Search` y llena un `ListBox`; botón "Cargar ahora" (`_session.Load(PresentationSnapshotBuilder.FromSong(...))` sobre el ítem seleccionado); botón "Agregar a la lista" deshabilitado hasta que exista una lista abierta (se habilita en la Task 9).
- [ ] Prueba manual: sembrar 2-3 canciones (vía `SongLibrary.Create` desde una consola de prueba temporal o test de integración manual), buscar por título parcial, cargar una y confirmar que público/escenario cambian.
- [ ] Suite completa + commit (`feat: add song search and load panel`).

## Task 9: columna central — lista de presentación

**Archivos:** modificar `MainWindow.xaml`, `MainWindow.xaml.cs`.

- [ ] `ComboBox` de listas (`PlaylistLibrary.List`), botón "Nueva lista" (pide nombre con `Microsoft.Win32`-style diálogo simple o `TextBox` inline; usa `PlaylistLibrary.Create`). Seleccionar una lista habilita "Agregar a la lista" en ambas pestañas de biblioteca (Task 8 y Task 10).
- [ ] `ListBox` de `PlaylistItemRecord` de la lista abierta, mostrando título resuelto (canción) o referencia legible (versículo). Botones "Subir"/"Bajar" recalculan el orden en memoria y llaman `Reorder`; "Quitar" llama `RemoveItem`. Doble clic o botón "Cargar" resuelve el ítem (`SongLibrary.Find` o `BibleLibrary.FindVerses` + `PresentationSnapshotBuilder`) y llama `_session.Load`.
- [ ] Prueba manual: crear una lista, agregar una canción y un versículo (una vez que la Task 10 esté disponible; si se ejecuta antes, agregar sólo canciones), reordenar, cargar cada ítem y confirmar que la sesión cambia.
- [ ] Suite completa + commit (`feat: add ordered playlist panel`).

## Task 10: columna izquierda — pestaña Biblia

**Archivos:** modificar `MainWindow.xaml`, `MainWindow.xaml.cs`.

- [ ] Segunda pestaña "Biblia": `ComboBox` de versión (`BibleLibrary.ListVersions`), `ComboBox` de libro dependiente de la versión elegida (`BibleLibrary.ListBooks`), `TextBox` numérico de capítulo, botón "Buscar capítulo" que llena un `ListBox` de versículos vía `FindVerses`. Mismos botones "Cargar ahora"/"Agregar a la lista" que la pestaña Canciones, usando `PresentationSnapshotBuilder.FromVerse`.
- [ ] Prueba manual: importar `valid-bible.xml` (fixture de Task 5) con un pequeño seed o flujo real si ya existe UI de importación; elegir versión/libro/capítulo, cargar un versículo, confirmar público/escenario.
- [ ] Suite completa + commit (`feat: add Bible browsing and load panel`).

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que el diseño (`2026-07-21-song-library-design.md`) está aprobado, incluida la distribución de tres columnas de su sección 8.
- [ ] Confirmar que `PresentationSession`, `PresentationItemSnapshot` y `SlideSnapshot` no se modifican.
- [ ] Confirmar que no se agrega ninguna dependencia de producción fuera de `Microsoft.Data.Sqlite`.
- [ ] Confirmar que ningún importador reemplaza una canción existente sin decisión explícita del operador.
- [ ] Confirmar que todo parseo XML deshabilita DTD y resolución de entidades externas.
- [ ] Confirmar que la extracción de ZIP valida rutas antes de escribir a disco.
- [ ] Confirmar que `Update` con revisión desalineada no escribe ninguna fila.
- [ ] Confirmar que todos los commits son locales y no hay `push`.
