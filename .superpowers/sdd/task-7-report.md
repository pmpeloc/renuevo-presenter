# Task 7 report: base SQLite y ciclo de vida de conexión (Task 1 del plan de biblioteca)

## Status

Implementada la Task 1 de `docs/superpowers/plans/2026-07-21-song-library-and-import.md`: dependencia SQLite centralizada y `LibraryDatabase` con el DDL completo de la sección 3 del diseño. Sin interfaces, sin DI, una única clase sellada con `IDisposable`.

## Dependencia

- `Microsoft.Data.Sqlite` 10.0.0 agregado a `Directory.Packages.props` y referenciado sin versión en `src/Renuevo.Presenter/Renuevo.Presenter.csproj` (mismo patrón que xunit).
- **Hallazgo no anticipado por el plan:** el primer `dotnet restore` falló con `NU1903` porque `SQLitePCLRaw.lib.e_sqlite3` 2.1.11 (dependencia transitiva mínima de `Microsoft.Data.Sqlite`) tiene una vulnerabilidad conocida (`CVE-2025-6965`, GHSA-2m69-gcr7-jv3q), y `TreatWarningsAsErrors=true` (`Directory.Build.props`) la convierte en error de build. Verifiqué en NuGet que `SQLitePCLRaw.bundle_e_sqlite3` 2.1.12 ya está publicado y que la dependencia declarada por `Microsoft.Data.Sqlite` es un mínimo (`>=2.1.11`, sin corchetes), así que fijé `SQLitePCLRaw.bundle_e_sqlite3` a `2.1.12` en `Directory.Packages.props` con un `PackageReference` explícito en el `.csproj` de producción. No es una dependencia nueva conceptualmente (ya viajaba transitiva); solo se fija la versión parcheada. Esto no estaba cubierto por el diseño ni el plan, pero es una decisión de seguridad mecánica (sección 16/CLAUDE.md), no de producto, así que la resolví sin parar a preguntar.
- `dotnet restore RenuevoPresenter.slnx --locked-mode` verificado en verde después de regenerar ambos `packages.lock.json` con `dotnet restore` normal.

## TDD de `LibraryDatabase`

- RED: `dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~LibraryDatabaseTests` falló con `CS0234: El tipo o el nombre del espacio de nombres 'Library' no existe en el espacio de nombres 'Renuevo.Presenter'` (razón esperada: `LibraryDatabase` todavía no existía).
- GREEN: mismo comando, `Correctas! - Con error: 0, Superado: 1, Omitido: 0, Total: 1` después de implementar `LibraryDatabase`.
- El test abre `LibraryDatabase` sobre un archivo temporal único, consulta `sqlite_master` y verifica que existan exactamente las tablas `songs`, `playlists`, `playlist_items`, `bible_versions`, `bible_verses`.

## Discrepancia plan/diseño (documentada, no bloqueante)

El bullet de la Task 1 dice "verificar que las **seis** tablas de la sección 3 del diseño existen", pero el bloque SQL de esa sección define **cinco** `CREATE TABLE` (`songs`, `playlists`, `playlist_items`, `bible_versions`, `bible_verses`) más dos índices. El DDL en sí es inequívoco y no admite una sexta tabla razonable (no hay tabla de migraciones ni de metadatos en el diseño). Interpreté el DDL de la sección 3 como fuente de verdad y probé las cinco tablas reales; dejo esto anotado para que se corrija el texto del plan si hace falta, en vez de inventar una tabla que el diseño no pide.

## Implementación

- `Library/LibraryDatabase.cs`: constructor recibe la ruta del archivo, abre `SqliteConnection`, ejecuta `PRAGMA journal_mode=WAL;` y luego el DDL completo (`CREATE TABLE IF NOT EXISTS` + los dos índices) en un único `ExecuteNonQuery`. Expone `SqliteConnection Connection { get; }` de solo lectura para las clases futuras de `Library/*`. Implementa `IDisposable` disponiendo la conexión.
- No se agregó framework de migraciones, ORM ni capa de abstracción — solo SQL parametrizado/DDL directo, como pide el plan.

## Verificación completa (evidencia fresca de esta sesión)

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

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
Correctas! - Con error:     0, Superado:    24, Omitido:     0, Total:    24, Duración: 130 ms

git diff --check
(sin errores; solo advertencias preexistentes de LF→CRLF en archivos .md no tocados por esta tarea, exit 0)

git status --short
(limpio después del commit)
```

Suite completa: 23 tests previos (etapa 1) + 1 nuevo (`LibraryDatabaseTests.CreatesSchemaOnFirstOpen`) = 24/24.

## Commit

Local únicamente, sin `push`:

```
171973375b44142a0cc88769549c7ccf669e017d build: add SQLite library database
6 files changed, 220 insertions(+), 2 deletions(-)
create mode 100644 src/Renuevo.Presenter/Library/LibraryDatabase.cs
create mode 100644 tests/Renuevo.Presenter.Tests/Library/LibraryDatabaseTests.cs
```

Incluye `Directory.Packages.props`, ambos `.csproj`/`packages.lock.json`, `LibraryDatabase.cs` y `LibraryDatabaseTests.cs`.

## Concerns / pendientes

- La discrepancia "cinco vs. seis tablas" entre plan y diseño (ver sección arriba) — no bloquea Task 1 pero conviene corregir el texto del plan antes de que otro agente lo lea literalmente.
- El pin de `SQLitePCLRaw.bundle_e_sqlite3` a 2.1.12 no estaba en el plan original; queda documentado acá por si se revisa la lista de dependencias aprobadas.
- No se tocó Task 2 en adelante, según lo pedido — falta CRUD de canciones, listas, importadores, puente a `PresentationSession` y rediseño de `MainWindow`.
- Durante `git status`/`git diff --check` en paralelo aparecieron dos `*.lock` huérfanos de 0 bytes en `.git/` (`index.lock`, `HEAD.lock`); confirmé que no había proceso `git` corriendo antes de borrarlos y el commit se completó sin pérdida de datos.
