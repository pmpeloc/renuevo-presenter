# Biblioteca de canciones, listas e importadores — diseño de la etapa 2

Fecha: 2026-07-21

Estado: aprobado

Plataforma: Windows 11

## 1. Objetivo

Entregar el paso 2 del orden aprobado (`docs/superpowers/specs/2026-07-20-renuevo-presenter-design.md`, sección 19): persistencia SQLite, CRUD de canciones, listas ordenadas de presentación e importadores de FreeShow y Biblias XML. No incluye FFmpeg, editor LAN ni Supabase.

Esta etapa reutiliza sin cambios `PresentationSession`, `PresentationItemSnapshot` y `SlideSnapshot` del prototipo (etapa 1). La biblioteca sólo produce instancias de esos tipos; no se modifica su contrato.

## 2. Alcance

### Incluido

- Base SQLite local con `Microsoft.Data.Sqlite` (ya aprobado en la especificación general, sección 4).
- CRUD de canciones: crear, editar, listar, buscar por título, borrado recuperable (`deleted_at`).
- Listas de presentación con referencias ordenadas a canciones (no duplican contenido).
- Importador FreeShow: `.show` y `.project` (JSON o ZIP con `data.json`), con vista previa y resolución de duplicados (Omitir/Reemplazar/Importar como copia).
- Importador de Biblias XML (esquema Beblia), con DTD/entidades externas deshabilitadas y validación previa a la importación.
- Selección de una canción o de un versículo desde la biblioteca construye un `PresentationItemSnapshot` y lo carga en `PresentationSession` existente.
- Rediseño de `MainWindow` a la distribución "Producción en vivo" de tres columnas (sección 6 de la especificación general): biblioteca a la izquierda, lista de presentación al centro, previews/estado de salidas a la derecha, barra superior de salidas/blackout/audio y barra inferior de atajos/métricas. Ver sección 8 de este documento.

### Explícitamente fuera de esta etapa

- Multimedia, FFmpeg, perfiles de video (etapa 3). La columna derecha reserva un espacio rotulado "Cola multimedia" sin funcionalidad, como marcador de layout únicamente.
- Editor LAN (etapa 4).
- Supabase, sincronización, usuarios y roles (etapa 5). La columna `updated_by` se fija a la constante `"local-operator"` definida en la especificación general (sección 13) para no romper compatibilidad de esquema cuando llegue esa etapa.
- Deduplicación de medios, temas visuales, edición carácter por carácter.

## 3. Esquema SQLite

Un único archivo de base en la carpeta de datos de la aplicación (`%LOCALAPPDATA%\Renuevo Presenter\library.db`), abierto con WAL (`PRAGMA journal_mode=WAL`) según la sección 14 de la especificación general.

```sql
CREATE TABLE IF NOT EXISTS songs (
    id TEXT PRIMARY KEY,
    title TEXT NOT NULL,
    search_text TEXT NOT NULL,
    payload TEXT NOT NULL,
    revision INTEGER NOT NULL DEFAULT 1,
    updated_by TEXT NOT NULL DEFAULT 'local-operator',
    updated_at TEXT NOT NULL,
    deleted_at TEXT NULL
);
CREATE INDEX IF NOT EXISTS idx_songs_search_text ON songs(search_text);

CREATE TABLE IF NOT EXISTS playlists (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    updated_at TEXT NOT NULL,
    deleted_at TEXT NULL
);

CREATE TABLE IF NOT EXISTS playlist_items (
    id TEXT PRIMARY KEY,
    playlist_id TEXT NOT NULL REFERENCES playlists(id),
    position INTEGER NOT NULL,
    item_type TEXT NOT NULL,      -- 'song' | 'bible_verse'
    item_ref TEXT NOT NULL        -- song.id, o "version_id/book/chapter/verse"
);
CREATE INDEX IF NOT EXISTS idx_playlist_items_playlist ON playlist_items(playlist_id, position);

CREATE TABLE IF NOT EXISTS bible_versions (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    abbreviation TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS bible_verses (
    version_id TEXT NOT NULL REFERENCES bible_versions(id),
    book TEXT NOT NULL,
    book_order INTEGER NOT NULL,  -- posición del libro tal como apareció en el XML importado
    chapter INTEGER NOT NULL,
    verse INTEGER NOT NULL,
    text TEXT NOT NULL,
    PRIMARY KEY (version_id, book, chapter, verse)
);
```

`ListBooks` selecciona `DISTINCT book, MIN(book_order)` agrupado y ordena por `book_order`, evitando depender del orden físico de filas de SQLite.

Decisión de forma: `songs.payload` es un TEXT JSON con metadatos (autor, compositor, editorial, copyright, CCLI, año, tonalidad), secciones, diapositivas y secuencia — la misma forma que la tabla `songs` de Supabase descrita en la sección 13 de la especificación general. Esto evita duplicar un modelo relacional de secciones/diapositivas que de todos modos se reescribirá completo en cada guardado, y deja la etapa 5 (sincronización) sin necesidad de transformar el esquema. No se crean tablas `song_sections` ni `song_slides`.

No se agrega ningún framework de migraciones. `CREATE TABLE IF NOT EXISTS` alcanza para esta etapa; si aparece un cambio de esquema incompatible se decide entonces con evidencia, según la regla de no construir para "después".

## 4. Modelo de dominio y CRUD

Namespace `Renuevo.Presenter.Library`, sin interfaces, sin DI, sin MVVM:

```csharp
public sealed record SongSection(string Key, string Label, IReadOnlyList<SlideSnapshot> Slides);

public sealed record SongRecord(
    Guid Id,
    string Title,
    string? Author,
    string? Composer,
    string? Publisher,
    string? Copyright,
    string? Ccli,
    int? Year,
    string? Key,
    IReadOnlyList<SongSection> Sections,
    IReadOnlyList<string> Sequence,
    int Revision,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt);
```

`SongLibrary` (clase sellada, una conexión SQLite por instancia, abierta al construirse) expone:

```csharp
public SongRecord Create(SongDraft draft);
public SongRecord Update(Guid id, int expectedRevision, SongDraft draft); // lanza ConcurrencyException si la revisión no coincide
public SongRecord? Find(Guid id);
public IReadOnlyList<SongSummary> Search(string? titleFilter); // excluye deleted_at
public void Delete(Guid id); // set deleted_at, no DELETE físico
```

`SongDraft` es el mismo conjunto de campos sin `Id`/`Revision`/`UpdatedAt`. `Update` implementa el control de concurrencia optimista local ya descrito en la sección 13 de la especificación general (comparar `expectedRevision` contra la fila antes de escribir, dentro de una transacción); si no coincide, se lanza y no se escribe nada. Esto es la base local del mismo mecanismo que usará el editor LAN en la etapa 4 — no se implementa antes de tiempo, sólo se deja la firma consistente.

`PlaylistLibrary` análogo para `playlists`/`playlist_items`:

```csharp
public PlaylistRecord Create(string name);
public IReadOnlyList<PlaylistSummary> List(); // excluye deleted_at, orden por updated_at desc
public PlaylistRecord? Find(Guid id); // incluye items ordenados por position
public PlaylistItemRecord AddItem(Guid playlistId, PlaylistItemDraft item); // agrega al final
public void RemoveItem(Guid playlistId, Guid itemId);
public void Reorder(Guid playlistId, IReadOnlyList<Guid> itemIdsInOrder);
public void Delete(Guid id); // recuperable, igual que canciones
```

`PlaylistSummary(Guid Id, string Name, DateTimeOffset UpdatedAt)`; `PlaylistItemRecord(Guid Id, int Position, string ItemType, string ItemRef)`; `PlaylistItemDraft(string ItemType, string ItemRef)`. `PlaylistRecord` agrega `IReadOnlyList<PlaylistItemRecord> Items` a los mismos campos de `PlaylistSummary`. Ninguno resuelve el contenido referenciado: eso lo hace la ventana al combinar `PlaylistItemRecord.ItemRef` con `SongLibrary.Find`/`BibleLibrary.FindVerses` y `PresentationSnapshotBuilder`.

`BibleLibrary` con `Import(...)` (ver sección 6) y las consultas mínimas que necesita el panel de biblioteca:

```csharp
public IReadOnlyList<BibleVersionRecord> ListVersions();
public IReadOnlyList<string> ListBooks(Guid versionId); // orden de aparición en el XML importado
public IReadOnlyList<BibleVerseRecord> FindVerses(Guid versionId, string book, int chapter);
```

### Puente hacia `PresentationSession`

Función pura sin estado, sin nueva clase innecesaria — un método estático:

```csharp
namespace Renuevo.Presenter.Library;

public static class PresentationSnapshotBuilder
{
    public static PresentationItemSnapshot FromSong(SongRecord song);
    public static PresentationItemSnapshot FromVerse(BibleVerseRecord verse);
}
```

`FromSong` recorre `Sequence` y concatena las diapositivas de cada `SongSection` en ese orden (permite coros repetidos, sección 8 de la especificación general). `FromVerse` aplica la regla de autoajuste/división de la sección 10: si el texto no entra en el tamaño mínimo configurado se divide por el signo de puntuación más cercano al centro, generando dos `SlideSnapshot` marcados `1/2`/`2/2`. El límite de tamaño se mide con `FormattedText` sobre el mismo `FontSize`/área segura que usa `PublicOutputWindow`, sin duplicar esa constante: se lee desde un valor compartido `PublicOutputWindow.SafeAreaFontSize` promovido a `internal const` si hace falta, o se pasa como parámetro — se decide durante la implementación, no se anticipa aquí una tercera clase.

## 5. Importador FreeShow

Namespace `Renuevo.Presenter.Import.FreeShow`. Usa sólo `System.Text.Json` y `System.IO.Compression` (BCL).

- `FreeShowShowParser.Parse(string json)`: castea el JSON documentado de `.show` a `SongDraft` (grupos → `SongSection`, letras → `SlideSnapshot`, orden preservado).
- `FreeShowProjectParser.Parse(Stream)`: acepta JSON de `.project` directo o ZIP con `data.json`. Antes de extraer cualquier entrada de ZIP valida que la ruta normalizada quede dentro del directorio temporal destino (previene path traversal, sección 16) y aplica un límite de tamaño total y por entrada.
- `FreeShowImportPreview`: dado un lote de canciones parseadas, detecta posibles duplicados contra la biblioteca existente, primero por CCLI y luego por título normalizado (minúsculas, sin acentos, espacios colapsados). Devuelve para cada una `New`, `PossibleDuplicate(SongRecord existing)`.
- La decisión Omitir/Reemplazar/Importar como copia la toma el operador por cada duplicado detectado; nunca hay reemplazo automático. "Reemplazar" exige el `Revision` actual de la canción existente (usa el mismo camino de `SongLibrary.Update`).

Estilos CSS, overlays, acciones, transiciones y fondos enlazados del `.show`/`.project` se ignoran explícitamente al parsear (no se leen esos campos).

## 6. Importador de Biblias XML

Namespace `Renuevo.Presenter.Import.Bibles`. Usa `System.Xml` con:

```csharp
new XmlReaderSettings
{
    DtdProcessing = DtdProcessing.Prohibit,
    XmlResolver = null
};
```

- `BibleXmlParser.Parse(Stream)` valida la raíz `bible` → `testament` → `book` → `chapter` → `verse` (esquema Beblia, sección 10 de la especificación general), extrae nombre/abreviatura de versión y produce `IReadOnlyList<BibleVerseDraft>`.
- Antes de confirmar se muestra versión, abreviatura y cantidad de libros/versículos leídos.
- La importación completa corre en una única transacción SQLite; un error de validación no escribe ninguna fila.
- Un XML con DTD declarado o entidad externa debe fallar con un mensaje explícito, no silenciarse.

## 7. Verificación mínima obligatoria (sección 18 de la especificación general)

- Parser de FreeShow con fixtures `.show` y `.project` (incluyendo ZIP).
- Parser XML con archivo válido, XML malformado, XML con DTD declarado, y un versículo que exige división por longitud.
- División de versículos por puntuación más cercana al centro.
- Secuencia de secciones repetidas (un coro citado dos veces en `Sequence` genera las diapositivas dos veces en el snapshot resultante).
- `SongLibrary.Update` con revisión desalineada lanza y no escribe.
- CRUD básico: crear, buscar, editar, borrar-recuperable, listar excluye borrados.
- `PresentationSnapshotBuilder.FromSong`/`FromVerse` producen el mismo resultado que consumía `PresentationSession` en la etapa 1 (no se modifica su contrato; el test lo ejercita con `PresentationSession.Load`).

No hay prueba física obligatoria para esta etapa (no toca proyección, video ni pantallas). Las pruebas de integración de importación (biblioteca FreeShow real, edición concurrente) se agregan cuando exista el editor LAN en la etapa 4, según la sección 18 de la especificación general.

## 8. Distribución de `MainWindow` (tres columnas)

Se reemplaza el `Grid` de filas único actual por la distribución "Producción en vivo" de la sección 6 de la especificación general, reutilizando los controles existentes (no se crean ventanas nuevas; sigue siendo la misma `MainWindow`):

- **Barra superior:** combos de pantalla pública/escenario, botón "Abrir salidas", estado de ambas salidas, blackout, mute y volumen — son exactamente los controles que hoy están en las filas superiores de `MainWindow.xaml`, reubicados en un `DockPanel`/`Grid` horizontal fijo (`Grid.Row="0"`).
- **Columna izquierda — biblioteca:** `TabControl` con dos pestañas.
  - Pestaña **Canciones**: `TextBox` de búsqueda (llama `SongLibrary.Search` con debounce simple de `DispatcherTimer`), `ListBox` de resultados, botón "Agregar a la lista" (usa `PlaylistLibrary.AddItem` sobre la lista actualmente abierta) y botón "Cargar ahora" (cortocircuito: carga directo en `PresentationSession` sin pasar por una lista, para el caso de una sola canción suelta).
  - Pestaña **Biblia**: `ComboBox` de versión (`BibleLibrary.ListVersions`), `ComboBox` de libro (`BibleLibrary.ListBooks`), `TextBox`/`Slider` numérico de capítulo, botón "Buscar capítulo" (`BibleLibrary.FindVerses`) que llena un `ListBox` de versículos con los mismos dos botones que canciones ("Agregar a la lista" / "Cargar ahora").
- **Columna central — lista de presentación:** `ComboBox` para elegir/crear la lista abierta (`PlaylistLibrary.List`/`Create`), `ListBox` ordenado de sus `PlaylistItemRecord` (título de canción o referencia de versículo resuelta para mostrar), botones "Subir"/"Bajar" (llaman `Reorder` con el nuevo orden calculado en memoria) y "Quitar". Doble clic o botón "Cargar" sobre un ítem de la lista resuelve su contenido (`SongLibrary.Find`/`BibleLibrary.FindVerses` + `PresentationSnapshotBuilder`) y llama `PresentationSession.Load`. No se implementa arrastrar-y-soltar; los botones Subir/Bajar alcanzan para esta etapa.
- **Columna derecha:** los controles que hoy muestran actual/siguiente, más el bloque de fondo de video (selector MP4, Compatible/Suave, mute, volumen — sin cambios), estado de ambas salidas y la línea de métricas con su botón "Copiar". Se agrega una sección estática rotulada "Cola multimedia (etapa 3)" sin controles funcionales, como marcador de layout.
- **Barra inferior:** atajos de teclado (sin cambios) y la etiqueta de perfil activo queda reservada para la etapa 3 (perfiles de video); por ahora sólo se muestra el texto de atajos, igual que hoy.

Los atajos de teclado (`Left`/`Right`/`Space`/`B`) y `OnPreviewKeyDown` no cambian de comportamiento; sólo cambia dónde viven los controles dentro del árbol visual. `HasInteractiveFocus` sigue funcionando porque revisa tipos base (`ButtonBase`, `RangeBase`, `Selector`, `TextBoxBase`), no nombres de control.

## 9. Decisiones aprobadas

1. **Layout:** se implementa el rediseño de tres columnas ahora (sección 8), no un panel mínimo.
2. **Ubicación del archivo SQLite:** `%LOCALAPPDATA%\Renuevo Presenter\library.db`.
3. **Alcance del importador FreeShow:** uno o varios `.show` por operación más un `.project` (JSON o ZIP), sin importación recursiva de carpetas. Se puede ampliar en una etapa posterior con evidencia de necesidad real.
