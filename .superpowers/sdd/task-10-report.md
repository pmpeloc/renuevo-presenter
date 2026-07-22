# Task 10 report: importador FreeShow (Task 4 del plan de biblioteca)

## Status

Implementada la Task 4 de `docs/superpowers/plans/2026-07-21-song-library-and-import.md`: `FreeShowShowParser`, `FreeShowProjectParser` y `FreeShowImportPreview`, sólo con `System.Text.Json` y `System.IO.Compression` (BCL), sin dependencias nuevas.

## Investigación previa del formato real (obligatoria antes de tocar código)

El diseño (sección 5) no trae el esquema JSON exacto de `.show`/`.project`. Antes de escribir parser o fixtures:

1. `WebFetch` a `https://freeshow.app/docs/format-show` y `https://freeshow.app/docs/format-project` — dieron una descripción general (correcta a alto nivel, pero resumida/parafraseada por el modelo del propio WebFetch, no literal).
2. Para obtener el esquema **literal**, bajé el código fuente real de FreeShow (`github.com/ChurchApps/FreeShow`, rama `main`) vía `curl` a `raw.githubusercontent.com`:
   - `src/types/Show.ts` — interfaces `Show`, `Slide`, `Item`, `Line`, `Layout`, `SlideData`, etc.
   - `src/types/Projects.ts` — interfaces `Project`, `ProjectShowRef`.
   - `src/frontend/converters/project.ts` — función `importProject(files)`, que hace `const { project, parentFolder, shows, overlays, effects, actions, media } = JSON.parse(content)`, confirmando la forma real del JSON de nivel superior de un `.project`.
   - `src/electron/data/export.ts` — función `exportShow`, que hace `JSON.stringify([id, show])`, y `src/electron/utils/files.ts` función `parseShow` con literal `as [string, Show] | null`: esto reveló que **`.show` es un array `[id, Show]`, no un objeto plano** — un detalle que no aparecía en el resumen de la página de docs y que una fixture "plausible" inventada de memoria casi con certeza habría tenido mal.

Este código fuente es la fuente de verdad usada para los fixtures y el parser. No se adivinó ninguna estructura.

## Archivos

- `Import/FreeShow/FreeShowShowParser.cs`: `Parse(string json)` + tipos DTO internos (`FreeShowShow`, `FreeShowShowMeta`, `FreeShowSlide`, `FreeShowItem`, `FreeShowLine`, `FreeShowTextRun`, `FreeShowLayout`, `FreeShowSlideRef`), reutilizados por `FreeShowProjectParser`.
- `Import/FreeShow/FreeShowProjectParser.cs`: `Parse(Stream stream) : IReadOnlyList<SongDraft>`.
- `Import/FreeShow/FreeShowImportPreview.cs`: `FreeShowImportResult` (base), `NewSong`, `PossibleDuplicateSong`, y `FreeShowImportPreview.Evaluate(SongLibrary, IReadOnlyList<SongDraft>)`.
- `tests/.../Import/FreeShow/FreeShowShowParserTests.cs`, `FreeShowProjectParserTests.cs`, `FreeShowImportPreviewTests.cs`.
- `tests/.../Import/fixtures/sample.show`, `sample.project`, `sample-project.zip` — construidos a mano con la forma real confirmada arriba (incluyen campos de estilo CSS, overlays, transiciones y fondos vinculados a propósito, para probar que el parser nunca los lee).
- `tests/Renuevo.Presenter.Tests.csproj`: agregado `<None Include="Import\fixtures\**\*" CopyToOutputDirectory="PreserveNewest" />` para que los fixtures viajen al directorio de salida del test (patrón estándar de MSBuild, no existía antes porque ninguna task previa necesitaba fixtures de archivo).

## TDD — ocho ciclos, con un bug real detectado por el propio RED/GREEN

### 1. `FreeShowShowParserTests.ParsesRealShowFixtureIntoSongDraft`

- RED: `CS0234` (`Import` no existía).
- Primer GREEN intentado: **falló** — `draft.Title` vino `null` en vez de `"Cuán Grande Es Él"`. Causa real: `System.Text.Json` por defecto compara nombres de propiedad con **case-sensitivity**, y el JSON real de FreeShow usa minúsculas (`"name"`, `"settings"`, `"meta"`...) mientras mis records C# usan PascalCase (`Name`, `Settings`, `Meta`...) — ningún campo bindeaba. Se corrigió agregando `JsonSerializerOptions { PropertyNameCaseInsensitive = true }` (`FreeShowShowParser.JsonOptions`, reutilizado también por `FreeShowProjectParser`). GREEN real después de esto: 1/1.
- El test verifica meta completo (`Author`/`Composer` null porque viene `""` en el fixture y se normaliza a `null`/`Publisher`/`Copyright`/`Ccli`/`Year` parseado a `int`/`Key`), 3 secciones (`Sections[i].Key` = id real de FreeShow, `Label` = `Slide.group`), texto de diapositiva concatenado línea por línea, y `Sequence` con el coro repetido dos veces preservando el orden de `layouts[activeLayout].slides`.

### 2–4. `FreeShowProjectParserTests` (tres ciclos reales, sin atajos)

1. **`ParsesDirectJsonIntoBatchOfSongDrafts`** — RED: `CS0103` (`FreeShowProjectParser` no existía). GREEN tras implementar sólo el camino JSON directo (sin ZIP todavía): lee `root.shows` (diccionario `{id: Show}`, **sin** el wrapper `[id, show]` que sí tiene el `.show` suelto — confirmado por `importProject` en `project.ts`), y reusa `FreeShowShowParser.BuildDraft` por cada entrada.
2. **`ParsesZipWithDataJsonIntoBatchOfSongDrafts`** — RED: `JsonReaderException: 'P' is an invalid start of a value` (el parser intentaba leer los bytes crudos del ZIP como JSON). Implementé detección de ZIP por firma de bytes (`PK\x03\x04`) + extracción **ingenua** (sin validar ruta todavía, a propósito) a un directorio temporal (`Directory.CreateTempSubdirectory`) para no adelantar el paso 3. GREEN.
3. **`RejectsZipEntryWithPathTraversalBeforeExtractingAnything`** — construí el ZIP malicioso en memoria dentro del test (`ZipArchive` en modo `Create`, una entrada `"../../evil.txt"` y otra `"data.json"` válida), no como fixture committeada, porque es más simple de mantener que craftear un binario a mano y el plan no la lista como fixture nombrada. RED real: `Assert.Throws<InvalidDataException>` falló con "No exception was thrown" — con la extracción ingenua del paso anterior, `evil.txt` se escribía silenciosamente fuera del directorio temporal sin ningún error (demuestra el problema real que la validación previene). Implementé la validación en dos pasadas: primero recorre **todas** las entradas verificando que `Path.GetFullPath(Path.Combine(tempDir, entry.FullName))` quede dentro de `tempDir` y que ningún tamaño (por entrada y acumulado) supere los límites (100 MB por entrada, 500 MB total), y recién en una segunda pasada extrae — así se cumple literalmente "rechazarse antes de extraer nada a disco" incluso si la entrada maliciosa no es la primera del ZIP. También agregué un límite de bytes copiados durante la extracción (`CopyWithLimit`) como defensa adicional, por si el tamaño declarado en el ZIP mintiera. GREEN: 3/3 en `FreeShowProjectParserTests`.

### 5–8. `FreeShowImportPreviewTests`

Igual que con `SongLibrary.Update` en la Task 2, dejé la implementación intermedia deliberadamente incompleta para forzar un RED real en el siguiente escenario:

1. **`NewSongWithNoExistingMatchIsNew`** — RED: `CS0103`/`CS0246` (`FreeShowImportPreview`/`NewSong` no existían). GREEN con un stub mínimo que siempre devuelve `NewSong` (sin consultar la biblioteca todavía).
2. **`SameCcliAsExistingSongIsPossibleDuplicate`** — RED real: el stub seguía devolviendo `NewSong` cuando se esperaba `PossibleDuplicateSong`. Implementé la comparación por CCLI exacto usando `SongLibrary.Search(null)` + `Find(id)` por cada resultado (única forma de acceder al campo `Ccli`, ya que `SongSummary` sólo expone `Id`/`Title`; ver "Concerns" abajo). GREEN.
3. **`NormalizedTitleMatchWithoutCcliIsPossibleDuplicate`** — RED real: sin fallback de título, dos canciones sin CCLI con títulos "Cuán Grande Es Él" vs. "  cuan   GRANDE es el  " seguían devolviendo `NewSong`. Implementé `NormalizeTitle` (NFD + descarte de marcas diacríticas `NonSpacingMark` + colapso de espacios con regex + minúsculas invariant) como respaldo cuando el CCLI no resuelve un match. GREEN.
4. **`DifferentSongWithNoCcliOrTitleOverlapIsNew`** — **sin RED propio**: con la lógica completa del paso 3 (CCLI primero, título normalizado después, si ninguno matchea → `New`), este escenario ya es la rama "else" de código ya implementado y ya probado; lo agregué y corrió en verde en el primer intento, sin ningún cambio de código. A diferencia de la Task 2 (donde `Update` correcto/incorrecto comparten un único método con un guard real que se podía diferir), acá los cuatro escenarios pedidos se resuelven con sólo tres incrementos de implementación reales — el cuarto es una confirmación de regresión, no una nueva pieza de lógica. Lo documento en vez de forzar un RED artificial con código intermedio incorrecto a propósito, que hubiera sido TDD de fachada.

Suite focal final: `--filter FullyQualifiedName~FreeShow` → **8/8**.

## Ambigüedades resueltas (no cubiertas por el diseño, documentadas en vez de decididas en silencio)

- **Título del `SongDraft`**: usé `show.name` (el campo que FreeShow realmente usa como nombre visible en toda la app), no `meta.title` (un campo de metadata secundario, casi siempre vacío en la práctica real de FreeShow).
- **`SongSection.Key`**: usé el id de FreeShow (la clave del diccionario `show.slides`), no el nombre del grupo (`Slide.group`). Esto es necesario para que una repetición real del mismo grupo (mismo id referenciado dos veces en `layouts[...].slides`, como el coro del fixture) colapse en una sola `SongSection` con `Sequence` repitiendo esa key — que es exactamente el comportamiento que pide la sección 9.1 del diseño general para Task 6. Si dos grupos distintos casualmente compartieran el mismo nombre ("Verso 1" en dos partes no relacionadas de la canción), con esta elección NO se fusionan por accidente, porque tienen ids distintos.
- **Metadatos vacíos (`""`) vs. ausentes**: el `meta` real de FreeShow suele traer cadenas vacías en vez de omitir el campo (p. ej. `"composer": ""`). Normalicé toda cadena vacía/sólo-espacios a `null` en `SongDraft` (`NormalizeOptional`), en vez de conservar `""`, para que una canción importada desde FreeShow no se vea distinta de una creada manualmente con "sin compositor".
- **`meta.year`**: es un `string` en FreeShow (p. ej. `"1949"`); se parsea con `int.TryParse` — si no es numérico o está vacío, `Year = null` sin lanzar excepción (dato opcional de metadatos, no un límite de confianza que amerite rechazar el archivo entero).
- **Ítems que no son texto** (media, timer, tabla, gráfico, etc.): el modelo real de `Item` tiene decenas de campos opcionales según el tipo; en vez de filtrar por `item.type == "text"` explícitamente, el extractor de texto sólo lee `item.Lines` — cualquier ítem sin `lines` (todos los no-texto) se ignora automáticamente sin necesidad de conocer cada tipo por separado. Mismo principio para "no leer estilos/overlays/transiciones/fondos": mis DTOs internos (`FreeShowSlide`, `FreeShowItem`, etc.) directamente **no declaran** esos campos (`style`, `align`, `Slide.settings.background`, `SlideData.background/overlays/transition`), así que es estructuralmente imposible leerlos por accidente, no sólo una promesa de no tocarlos.
- **`FreeShowImportPreview` recorre la biblioteca con `Search(null)` + `Find` por cada canción** (O(n) consultas): es la única forma de comparar por CCLI con la API actual de `SongLibrary`, porque `SongSummary` (lo que devuelve `Search`) sólo trae `Id`/`Title`, no `Ccli`. Para una biblioteca de canciones de iglesia (cientos, no millones) esto es aceptable como operación de importación puntual; si se vuelve un cuello de botella real, se puede agregar una consulta indexada por CCLI en `SongLibrary` más adelante (no antes, sin evidencia de necesidad).
- **Fixture del ZIP malicioso**: no se agregó como archivo committeado bajo `fixtures/` (el plan sólo nombra `sample.show`, `sample.project`, `sample-project.zip`); se construye en memoria dentro del test, más simple de mantener que un binario crafteado a mano y con el mismo valor probatorio.

## Verificación completa (evidencia fresca de esta sesión)

Antes de tocar código confirmé que no hubiera ninguna instancia de la app corriendo (`Get-Process -Name "Renuevo.Presenter"` sin resultados) — no hizo falta `dotnet run` para esta task tampoco (sólo parsers e importadores, sin UI).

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
Tiempo transcurrido 00:00:01.52

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
Correctas! - Con error:     0, Superado:    45, Omitido:     0, Total:    45, Duración: 425 ms

git diff --check
(sin salida, exit 0)

git status --short
(limpio después del commit)
```

Suite completa: 37 tests previos (etapa 1 y Tasks 1-3 de esta etapa) + 8 nuevos de FreeShow = **45/45**.

## Commit

Local únicamente, sin `push`:

```
a3c59a1 feat: add FreeShow show and project import
10 files changed, 747 insertions(+)
create mode 100644 src/Renuevo.Presenter/Import/FreeShow/FreeShowImportPreview.cs
create mode 100644 src/Renuevo.Presenter/Import/FreeShow/FreeShowProjectParser.cs
create mode 100644 src/Renuevo.Presenter/Import/FreeShow/FreeShowShowParser.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Import/FreeShow/FreeShowImportPreviewTests.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Import/FreeShow/FreeShowProjectParserTests.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Import/FreeShow/FreeShowShowParserTests.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Import/fixtures/sample-project.zip
create mode 100644 tests/Renuevo.Presenter.Tests/Import/fixtures/sample.project
create mode 100644 tests/Renuevo.Presenter.Tests/Import/fixtures/sample.show
```

(También incluye la modificación de `tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj` para copiar los fixtures.)

## Concerns / pendientes

- `FreeShowImportPreview.Evaluate` es O(n) en `Find` por canción existente — aceptable ahora, documentado arriba como posible optimización futura si hace falta.
- No se probó contra un archivo `.show`/`.project` real exportado desde la aplicación FreeShow instalada (no está disponible en este entorno); los fixtures se basan en el código fuente real de FreeShow, no en un archivo de muestra oficial descargado. Si en algún momento aparece un archivo real de un usuario, vale la pena correrlo contra el parser como prueba de humo adicional.
- No se tocó Task 5 en adelante, según lo pedido — falta el importador de Biblias XML, `PresentationSnapshotBuilder` y el rediseño de `MainWindow`.
- Las decisiones/documentación de Tasks 1-3 (cinco vs. seis tablas, pin de `SQLitePCLRaw.bundle_e_sqlite3`, forma de `SongSummary`, huecos de `position` en `PlaylistLibrary`) siguen en `task-7-report.md`, `task-8-report.md` y `task-9-report.md`; no hubo novedades sobre ellas en esta task.
