# Task 31 — importar Biblias desde la UI

Fecha: 2026-07-28

Rama: `main` (repositorio principal).

Depende de: `docs/superpowers/specs/2026-07-28-song-and-bible-import-ui-design.md`, `docs/superpowers/plans/2026-07-28-song-and-bible-import-ui.md` (Task 2). Sigue a [task-30-report.md](task-30-report.md).

## Contexto

`BibleXmlParser`/`BibleLibrary.Import` ya existían y estaban probados desde la etapa 2, pero `MainWindow` no tenía ningún botón para importar una Biblia. A diferencia de FreeShow, este flujo no tiene vista previa: una Biblia es un archivo por versión, no una lista de ítems individuales para revisar uno por uno (decisión explícita del diseño, sección 4).

## Cambio

Sólo wiring en `MainWindow.xaml`/`.xaml.cs`, sin archivos nuevos ni lógica pura nueva:

- `MainWindow.xaml`: botón "Importar Biblia…" en la pestaña Biblia.
- `MainWindow.xaml.cs`: `OnImportBible` — `OpenFileDialog` filtrado a `*.xml` → `BibleXmlParser.Parse(stream)` (si falla: `MessageBox` con el motivo, mismo patrón que `OnImportMedia`) → si es válido, `_bibleLibrary.Import(versionName, versionAbbreviation, verses)` → `RefreshBibleVersions()` para refrescar el combo.

No se agregó deduplicación (explícitamente fuera de alcance, sección 2 del diseño): reimportar el mismo archivo produce dos versiones idénticas en el combo, riesgo aceptado.

## TDD — nota sobre cobertura automatizada

Sin lógica nueva que testear: es un llamado directo a `BibleXmlParser.Parse`/`BibleLibrary.Import`, ambos ya probados desde la etapa 2. Mismo precedente que `OnImportMedia` (wiring de UI verificado manualmente, sin test automatizado para el code-behind del diálogo).

## Verificación

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 105, Omitido: 0, Total: 105, Duración: 5 s

git diff --check → exit code 0 (limpio)
```

## Prueba manual — resultado real, con limitación honesta

**No pude completar el click-through real** descripto en el plan (importar un XML de Biblia real, confirmar que la nueva versión aparece en el combo, navegar libro/capítulo/versículo, agregar un versículo a una lista de presentación) — mismo límite que en [task-30-report.md](task-30-report.md): sin manejo interactivo de displays ni automatización de diálogos nativos en este entorno.

**Pendiente de que el usuario confirme manualmente**, siguiendo el paso del plan:
1. Importar un XML de Biblia real → verificar que la nueva versión aparece en el combo, que se pueden navegar libro/capítulo/versículo, y que un versículo se puede agregar a una lista de presentación.

## Concerns / pendientes

- Ninguno de código. Mismo pendiente de verificación manual con GUI real que Task 1.

## Commit

Local, sin `push`:

```
6d82dd9 feat: add the Bible import button to MainWindow
```

## Estado final del repositorio

```
git status --short → (limpio, salvo este mismo reporte antes de agregarlo)

git log -6 --oneline --decorate (antes del commit de este reporte)
debe527 (HEAD -> main) docs: report the FreeShow import UI wiring (task 30)
6d82dd9 feat: add the Bible import button to MainWindow
4f91718 feat: add the FreeShow import button and preview dialog to MainWindow
2c53e99 feat: parse and preview FreeShow imports before creating songs
1b77197 docs: design and plan connecting FreeShow/Bible import to the UI
dbf66a7 (local-scan/main) docs: report the MediaPlayer warm-up fix (task 29)
```

Este reporte se agrega en un commit posterior (`docs: report the Bible import UI wiring (task 31)`, hash exacto confirmado después del commit, ver `git log`). Todos los commits de esta sesión son locales; no se ejecutó `git push`.
