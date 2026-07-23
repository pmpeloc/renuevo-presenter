# Task 23 — fix urgente: bitrate faltante en la normalización a máster (post-3A)

Fecha: 2026-07-23

Rama: `main` (repositorio principal, sin worktree — la etapa 3A ya estaba mergeada a `main` al empezar esta tarea).

## Contexto

La prueba manual de la Task 8 (3A) mostró másters muy pixelados y con movimiento "lento". El usuario confirmó con `ffprobe` que los másters quedaban a ~250 kbps para 1920×1080 30fps y corrigió la especificación (`docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md`, sección 8, commit `e8dca4b`) agregando `-b:v 6M` al comando de máster (y `-b:v 3M` para la variante 720p, documentado para 3B, sin código todavía).

## Verificación del estado real antes de tocar código

```
git status --short   → (vacío)
git log -5 --oneline --decorate
  e8dca4b (HEAD -> main) docs: fix missing FFmpeg bitrate in the media library design (section 8)
  6b31bfe (stage3-media-library) docs: close out stage 3A (media library and FFmpeg queue, plan 3A)
  15f8097 docs: report the queue test-helper locking fix (post final review)
  7d4c845 fix: lock shared Connection access in queue test helpers
  cfe1c8c docs: report Task 9 of the media library and FFmpeg stage
```

Coincide exactamente con lo esperado por el prompt. Se confirmó además que `[assembly: InternalsVisibleTo("Renuevo.Presenter.Tests")]` ya existe en `src/Renuevo.Presenter/Ffmpeg/ProcessRunner.cs` (aplicado a nivel de ensamblado), así que cambiar `BuildMasterArguments` a `internal` no requirió tocar el `.csproj`.

## Cambio

Único archivo de producción tocado: `src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs`.

1. Visibilidad de `BuildMasterArguments`: `private static` → `internal static` (mismo patrón ya usado en el proyecto, sin cambios de proyecto necesarios).
2. Argumento agregado al array: `"-b:v", "6M"`, en la posición que fija la sección 8 corregida del diseño (después de `-c:v h264_mf`, antes de `-pix_fmt yuv420p`).

## Evidencia TDD

**RED** (test `BuildMasterArgumentsIncludesExplicitBitrate`, `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs`, con la visibilidad ya cambiada a `internal` pero sin el argumento agregado):

```
dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~BuildMasterArgumentsIncludesExplicitBitrate

[FAIL] Renuevo.Presenter.Tests.Ffmpeg.MediaNormalizationQueueTests.BuildMasterArgumentsIncludesExplicitBitrate
Mensaje de error:
 Expected "-b:v" to be present in the FFmpeg master arguments.
Con error! - Con error:     1, Superado:     0, Omitido:     0, Total:     1, Duración: 170 ms
```

Falla por la razón esperada (falta el argumento), no un error de compilación — confirma que el acceso `internal` desde el proyecto de tests ya funcionaba antes de escribir el fix.

**GREEN** (después de agregar `"-b:v", "6M"`):

```
dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~BuildMasterArgumentsIncludesExplicitBitrate

Correctas! - Con error:     0, Superado:     1, Omitido:     0, Total:     1, Duración: 101 ms
```

## Verificación adicional con FFmpeg/FFprobe reales

Los binarios reales SÍ están presentes en este entorno, en `src/Renuevo.Presenter/bin/Release/net10.0-windows/tools/ffmpeg/` (`ffmpeg.exe`/`ffprobe.exe`, copiados por el build — no en PATH del sistema, no comiteados al repo).

No tengo acceso a los videos originales que el usuario importó en su prueba manual (`MediaImporter` nunca vuelve a leer `original_path`, sólo lo guarda para mostrarlo — por diseño, sección 6 del spec). Sí encontré, bajo `%LOCALAPPDATA%\Renuevo Presenter\media\master\`, los dos másters de ~250 kbps que la prueba manual del usuario generó.

**Antes del fix** (probé uno de esos dos másters ya existentes con `ffprobe` real):

```
ffprobe -v error -print_format json -show_format -show_streams "9189012a-e964-4660-a082-bc830afe4c46.mp4"

"codec_type": "video", "width": 1920, "height": 1080, "r_frame_rate": "30/1",
"bit_rate": "291920"   ← ~292 kbps, consistente con lo reportado por el usuario (~250 kbps)
```

**Después del fix:** no tengo el archivo original de esa importación, así que en vez de re-importar (imposible sin el original), volví a correr el comando de FFmpeg ya corregido (`-b:v 6M`) usando ese mismo máster degradado como entrada — el objetivo es confirmar empíricamente que `h264_mf` respeta `-b:v` ahora, no reproducir la calidad de un original que no tengo:

```
ffmpeg -y -i <master ~292kbps existente> -map 0:v:0 -map 0:a:0? \
  -vf "scale=w=min(iw\,1920):h=min(ih\,1080):force_original_aspect_ratio=decrease" \
  -r 30 -c:v h264_mf -b:v 6M -pix_fmt yuv420p -c:a aac -ar 48000 -ac 2 \
  -movflags +faststart <salida>

Stream #0:0: Video: h264 ... 1920x1080 ... q=2-31, 6000 kb/s, 30 fps ...
[out#0/mp4] ... Lsize= 9617KiB time=00:00:30.06 bitrate=2620.3kbits/s

ffprobe -v error -print_format json -show_streams <salida>
"codec_type": "video", "width": 1920, "height": 1080, "r_frame_rate": "30/1",
"bit_rate": "2610626"   ← ~2.61 Mbps
```

**Resultado:** el bitrate pasó de ~292 kbps a ~2.61 Mbps — casi 9× más, y lejos de los ~250 kbps rotos que reportó el usuario. `h264_mf` sí respeta `-b:v` (el log de ffmpeg muestra que pidió explícitamente "6000 kb/s" como target). No llegó al techo de 6 Mbps porque la fuente usada como entrada para esta verificación ya era un video degradado sin suficiente detalle/complejidad visual para que el control de tasa de `h264_mf` necesite gastar el presupuesto completo — no hay forma de recuperar detalle que el original de 292 kbps ya perdió. Esto confirma que el bug (caída al default roto) está resuelto; no confirma la calidad final exacta contra un original limpio de 1920×1080, porque no tengo ese original disponible en este entorno.

**Pendiente, a criterio tuyo:** si querés confirmación con un original limpio (no un re-encode del master ya degradado), lo ideal es que vos reimportes uno de los dos videos originales desde la app — eso generará el máster definitivo con el bitrate correcto desde una fuente sin degradar previamente.

No se probó visualmente un frame extraído (no tengo forma de ver la imagen en este entorno no interactivo); el salto de bitrate de casi 9× y el log explícito de FFmpeg pidiendo 6000 kb/s son la evidencia disponible.

## Verificación estándar

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 90, Omitido: 0, Total: 90, Duración: 3 s

git diff --check
  → exit code 0 (limpio)

git status --short (antes del commit)
  → M src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs
    M tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs
```

(90 tests: 89 al cierre de 3A, +1 nuevo de este fix.)

## Nota operativa: lock de git obsoleto

Al intentar el commit apareció `fatal: cannot lock ref 'HEAD': Unable to create '.git/HEAD.lock': File exists`. Verifiqué que no había ningún proceso git corriendo (`tasklist` sin coincidencias) antes de borrar el lock file obsoleto (`.git/HEAD.lock`, 0 bytes, con timestamp anterior a esta sesión — probablemente residuo del commit `e8dca4b` que hiciste vos). El commit se completó normalmente después.

## Commit

```
846d7b2 fix: set explicit master bitrate for h264_mf normalization
```

Local únicamente, sin `push`. `git log -3 --oneline`:
```
846d7b2 (HEAD -> main) fix: set explicit master bitrate for h264_mf normalization
e8dca4b docs: fix missing FFmpeg bitrate in the media library design (section 8)
6b31bfe (stage3-media-library) docs: close out stage 3A (media library and FFmpeg queue, plan 3A)
```

## No se tocó

Nada de la variante 720p, perfiles Bajo consumo/Alta calidad, ni "Elegir MP4…" — sólo `BuildMasterArguments` en `MediaNormalizationQueue.cs` y el test nuevo.
