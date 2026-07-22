# Task 11 report: importador de Biblias XML (Task 5 del plan de biblioteca)

## Status

Implementada la Task 5 de `docs/superpowers/plans/2026-07-21-song-library-and-import.md`: `BibleXmlParser` (esquema Beblia real, DTD/entidades externas deshabilitadas) y `BibleLibrary.Import` (persistencia transaccional) sobre la misma `LibraryDatabase` que `SongLibrary`/`PlaylistLibrary`.

## Investigación previa del esquema real (obligatoria antes de tocar código)

El diseño (sección 6 de `song-library-design.md` y sección 10 de la especificación general) describe el esquema a alto nivel (`bible → testament → book → chapter → verse`, números en atributos) pero no da los nombres exactos de atributos. Antes de escribir parser o fixtures:

1. Encontré el repositorio real citado por el diseño: `github.com/Beblia/Holy-Bible-XML-Format` (vía búsqueda de GitHub).
2. Bajé una muestra real y completa de cabecera vía `curl -r 0-3000` sobre `raw.githubusercontent.com/Beblia/Holy-Bible-XML-Format/master/EnglishKJBible.xml` (un archivo real del repositorio, no un fixture inventado), confirmando la forma exacta:
   ```xml
   <bible translation="English KJV" status="Public Domain">
     <testament name="Old">
       <book number="1">
         <chapter number="1">
           <verse number="1">In the beginning God created the heaven and the earth.</verse>
   ```
3. También revisé `github.com/nguyer/beblia-ebook` (una herramienta de conversión que consume archivos Beblia reales) — su `transform.xsl` usa XPath literal (`bible/@translation`, `bible/testament/book`, `book/@number`, `book/@name`, `chapter/@number`, `verse/@number`, texto del verso como `current()`) que confirma independientemente la misma estructura, y su `README.md` documenta explícitamente que **el atributo `name` en `book` es opcional** ("Beblia does not contain information for paragraph breaks... Most Beblia XML files that I have seen do not include the names of the books"; y el propio `EnglishKJBible.xml` real que bajé **no tiene `name` en `<book>`**, sólo `number`).

Dos hallazgos no anticipables sin esta verificación:
- El nombre de la versión va en `bible/@translation`, no en un elemento o atributo separado de "nombre"/"abreviatura".
- No existe ningún campo de **abreviatura** en el esquema real (ver "Ambigüedades" abajo).

## Archivos

- `Import/Bibles/BibleXmlParser.cs`: `BibleVerseDraft(string Book, int BookOrder, int Chapter, int Verse, string Text)` (tipo de datos, sin test propio) + `BibleXmlParser.Parse(Stream) : (string VersionName, string VersionAbbreviation, IReadOnlyList<BibleVerseDraft> Verses)` (tupla con nombres, no un tipo nuevo — evita agregar un tipo público sólo para envolver 3 valores).
- `Library/BibleVersionRecord.cs`, `BibleVerseRecord.cs`: tipos de datos que reflejan las tablas `bible_versions`/`bible_verses` de la sección 3 del diseño. `BibleVerseRecord` no lo devuelve ningún método todavía (no hay `FindVerses` en esta task, tal como pediste); se creó porque la lista de archivos de esta task lo pide explícitamente.
- `Library/BibleLibrary.cs`: `Import(string versionName, string versionAbbreviation, IReadOnlyList<BibleVerseDraft> verses) : BibleVersionRecord`. Recibe datos ya parseados (no un `Stream`) porque el diseño (sección 10, paso 4: "Muestra versión y cantidad de libros antes de confirmar") separa el parseo/preview de la persistencia — un futuro `MainWindow` llamará `BibleXmlParser.Parse` primero para mostrar el preview, y sólo después `BibleLibrary.Import` con los mismos datos ya parseados.
- `tests/.../Import/Bibles/BibleXmlParserTests.cs`, `tests/.../Library/BibleLibraryTests.cs`.
- `tests/.../Import/fixtures/valid-bible.xml`, `malformed-bible.xml`, `dtd-bible.xml` — construidos con la forma real confirmada arriba.

## TDD — cinco pruebas, dos de ellas sin RED propio (documentado, no forzado)

1. **`ParsesValidBibleIntoVersionAndVerses`** — RED: `CS0234` (`Bibles` no existía). GREEN tras implementar `Parse` completo, incluidas las validaciones de forma (`FormatException` si falta la raíz `bible`, el atributo `translation`, `number` en `book`/`chapter`/`verse`). Fixture: 1 libro ("Génesis", con `name` presente), 1 capítulo, 2 versículos.

2. **`MalformedXmlThrowsSpecificParseException`** — **sin RED propio**: el fixture tiene un `<verse>` sin cerrar antes de `</chapter>` (XML genuinamente no bien formado). Al agregar este test contra la implementación ya existente del paso 1, pasó de inmediato: `XDocument.Load` ya lanza `System.Xml.XmlException` por sí sola ante XML mal formado — es una garantía del lector XML del BCL, no algo que yo haya implementado. Lo dejo documentado en vez de forzar un cambio de código artificial para simular un RED que no existía.

3. **`DtdIsProhibitedAndExternalEntityIsNeverResolved`** — para forzar un RED real acá, implementé el paso 1 con `DtdProcessing = DtdProcessing.Parse` (permisivo) a propósito, sin `XmlResolver`. Al correr este test contra esa versión permisiva, **pasó igual, sin ningún cambio de código** — hallazgo real: en .NET 10 (y desde .NET Core), `XmlReaderSettings.XmlResolver` **ya es `null` por defecto** (a diferencia de .NET Framework, donde por defecto era `XmlUrlResolver`). Con resolver nulo, la entidad externa `&xxe;` no puede resolverse sin importar el valor de `DtdProcessing`, y el lector lanza `XmlException` igual. Confirmé esto no sólo por la ausencia de RED, sino verificando `dotnet --version` (`10.0.302`) y que el mensaje de la excepción no contiene el nombre del archivo señuelo (`this-file-should-never-be-read-by-the-parser.txt`), es decir, nunca se intentó abrir ese archivo. De todas formas cambié la configuración a `DtdProcessing.Prohibit` + `XmlResolver = null` explícitos, tal como exige el diseño/CLAUDE.md — no por necesidad empírica en este runtime puntual, sino porque es lo correcto, auto-documentado, y no depende de un valor por defecto que podría cambiar entre versiones de .NET o quedar oculto para el próximo que lea el código.

4. **`ImportPersistsVersionAndAllVersesInOneTransaction`** — RED: `CS0246` (`BibleLibrary` no existía). GREEN tras implementar `Import` (transacción SQLite explícita, `INSERT` de versión + versículos con un único `SqliteCommand` reutilizado y re-parametrizado por versículo).

5. **`ImportRollsBackCompletelyWhenAVerseIsInvalidMidBatch`** — **sin RED propio**: construí una lista de 2 `BibleVerseDraft` con la MISMA clave primaria `(book, chapter, verse)` para forzar una violación real de restricción SQLite a mitad de lote (simula "una fila inválida a mitad de archivo" al nivel de persistencia, no de parseo). Al correr este test contra la implementación ya existente del paso 4, pasó de inmediato: el patrón `using var transaction = _database.Connection.BeginTransaction();` sin `Commit()` explícito antes de que la excepción se propague ya revierte solo al hacer `Dispose()` — comportamiento documentado de `Microsoft.Data.Sqlite.SqliteTransaction`, el mismo patrón ya usado (sin necesidad de `try/catch/Rollback` manual) en `SongLibrary`/`PlaylistLibrary` desde tasks anteriores. Verifiqué con `SELECT COUNT(*)` crudo contra `bible_versions`/`bible_verses` que ambas tablas quedan en cero filas tras la excepción.

Interpretación de "probalo con un fixture que sea válido hasta cierto punto y después tenga un versículo malformado": en vez de un fixture `.xml`, usé una lista `List<BibleVerseDraft>` construida directamente en el test con una clave duplicada. Los motivos: (a) un fixture con un versículo "malformado" en el sentido de `BibleXmlParser` (número no numérico, atributo faltante) haría fallar el **parseo**, nunca llegaría a `BibleLibrary.Import` con datos parciales — probaría el fail-fast del parser (ya cubierto por otros tests), no la atomicidad transaccional de `Import` en sí; (b) una clave primaria duplicada es un escenario realista de "fila inválida" que sí llega hasta la capa de persistencia y ejercita genuinamente la transacción SQLite de `Import`, que es lo que pide el enunciado ("`Import` persiste... en una transacción; una fila inválida a mitad de archivo no deja filas parciales" — la responsabilidad bajo prueba es la de `Import`, no la del parser).

Suite focal final: `--filter "FullyQualifiedName~Bible"` → **5/5**.

## Ambigüedades resueltas (no cubiertas por el diseño, documentadas en vez de decididas en silencio)

- **Abreviatura de versión**: el esquema real de Beblia sólo tiene `bible/@translation` (un único string, p. ej. `"English KJV"`); no existe ningún atributo o elemento separado de abreviatura. Como `bible_versions.abbreviation` es `NOT NULL` en el diseño (sección 3), usé el mismo valor de `translation` para `Name` y `Abbreviation` (duplicado), en vez de inventar un algoritmo de acortamiento (iniciales, truncado, etc.) que adivinaría una semántica que el archivo fuente no expresa. Si se quiere una abreviatura más corta, es una edición manual del operador (fuera del alcance de este parser) o una decisión de producto a tomar con evidencia real, no algo para resolver en silencio acá.
- **Nombre de libro sin atributo `name`**: confirmé que archivos reales de Beblia (como `EnglishKJBible.xml`, uno de los más comunes del repositorio) **no** traen `book/@name`, sólo `book/@number`. Como `bible_verses.book` es `TEXT NOT NULL` y no hay una tabla canónica de nombres de libros en el diseño, cuando falta `@name` uso el propio `@number` como texto (p. ej. `"1"` en vez de `"Genesis"`) — preserva los datos sin inventar una traducción de nombres que podría ser incorrecta para idiomas/cánones no estándar (Beblia incluye cientos de traducciones en decenas de idiomas, con variaciones de canon). No se agregó ninguna tabla de nombres de libros embebida (habría que curarla y podría quedar mal para traducciones no inglesas) — si hace falta en una task futura, se decide con evidencia real de necesidad.
- **`book_order`**: contador secuencial (0, 1, 2...) según el orden real de aparición de cada `<book>` en el XML, recorriendo `testament/book` en orden de documento sin reiniciar entre "Antiguo"/"Nuevo" testamento (la tabla `bible_verses` no tiene columna de testamento, sólo `book`/`book_order`, así que el orden debe ser global). Completado ahora aunque `ListBooks` no se implemente todavía, como pediste, para no tener que retocar el parser en una task futura.
- **Excepción de "XML malformado" vs. "DTD prohibido"**: ambas terminan siendo `System.Xml.XmlException` (la del BCL, no una excepción propia) — es "específica" en el sentido de que identifica claramente la causa (mal formado vs. DTD prohibido) en su propio mensaje, y evita reinventar un tipo de excepción que el framework ya modela correctamente.

## Verificación completa (evidencia fresca de esta sesión)

Antes de tocar código confirmé que no hubiera ninguna instancia de la app corriendo (`Get-Process -Name "Renuevo.Presenter"` sin resultados); no hizo falta `dotnet run` (sólo parser e importador, sin UI).

```
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
OK .NET SDK 10.0.302
OK git version 2.54.0.windows.1
Entorno mínimo listo.

dotnet restore RenuevoPresenter.slnx --locked-mode
Determinando los proyectos que se van a restaurar...
Todos los proyectos están actualizados para la restauración.

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false
Compilación correcta.
    0 Advertencia(s)
    0 Errores
Tiempo transcurrido 00:00:01.20

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
Correctas! - Con error:     0, Superado:    50, Omitido:     0, Total:    50, Duración: 315 ms

git diff --check
(sin salida, exit 0)

git status --short
(limpio después del commit)
```

Suite completa: 45 tests previos (etapa 1 y Tasks 1-4 de esta etapa) + 5 nuevos de Biblias = **50/50**.

## Commit

Local únicamente, sin `push`:

```
60ca2f9 feat: add Bible XML import with disabled DTD
9 files changed, 302 insertions(+)
create mode 100644 src/Renuevo.Presenter/Import/Bibles/BibleXmlParser.cs
create mode 100644 src/Renuevo.Presenter/Library/BibleLibrary.cs
create mode 100644 src/Renuevo.Presenter/Library/BibleVerseRecord.cs
create mode 100644 src/Renuevo.Presenter/Library/BibleVersionRecord.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Import/Bibles/BibleXmlParserTests.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Import/fixtures/dtd-bible.xml
create mode 100644 tests/Renuevo.Presenter.Tests/Import/fixtures/malformed-bible.xml
create mode 100644 tests/Renuevo.Presenter.Tests/Import/fixtures/valid-bible.xml
create mode 100644 tests/Renuevo.Presenter.Tests/Library/BibleLibraryTests.cs
```

## Concerns / pendientes

- Sin tabla de nombres canónicos de libros: cuando el XML de origen no trae `book/@name` (caso común, confirmado con un archivo real), el libro queda identificado por su número como texto. Documentado arriba; a revisar con evidencia real si se necesita una lista de nombres en una task futura.
- `Abbreviation` duplica `Name` porque el esquema real no tiene un campo separado — documentado arriba.
- No se implementaron `ListBooks`/`ListVersions`/`FindVerses` en esta task, según lo pedido explícitamente por el usuario. `book_order` ya quedó completo para que `ListBooks` no necesite retocar el parser.
- No se tocó Task 6 en adelante — falta `PresentationSnapshotBuilder` y el rediseño de `MainWindow`.
- Las decisiones/documentación de Tasks 1-4 (cinco vs. seis tablas, pin de `SQLitePCLRaw.bundle_e_sqlite3`, forma de `SongSummary`, huecos de `position` en `PlaylistLibrary`, normalización de metadatos FreeShow) siguen en `task-7-report.md` a `task-10-report.md`; no hubo novedades sobre ellas en esta task.
