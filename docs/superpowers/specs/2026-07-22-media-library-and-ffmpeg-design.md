# Biblioteca multimedia y cola FFmpeg — diseño de la etapa 3

Fecha: 2026-07-22

Estado: aprobado

Plataforma: Windows 11

## 1. Objetivo

Entregar el paso 3 del orden aprobado (`docs/superpowers/specs/2026-07-20-renuevo-presenter-design.md`, sección 19): importación validada de video de fondo, normalización a un máster H.264 mediante FFmpeg fuera de horas de proyección, generación bajo demanda de una variante 720p, y dos perfiles de reproducción (Bajo consumo/Alta calidad) integrados con el `BackgroundPlayer` existente.

Esta etapa se divide en dos sub-etapas con planes de implementación separados y secuenciados:

- **3A — importación, biblioteca y cola.** Persistencia (`media`, `ffmpeg_jobs`), validación FFprobe, ejecución segura de FFmpeg, cola que respeta "proyección activa", recuperación tras reinicio. Sin selector de reproducción nuevo: sólo lo mínimo de UI para importar y ver estado (activa el bloque ya reservado "Cola multimedia (etapa 3)").
- **3B — perfiles y reproducción.** Perfiles Bajo consumo/Alta calidad, reemplazo del selector "Elegir MP4…" por "Importar medio…" + selección desde la biblioteca, generación bajo demanda de la variante 720p, integración final con `BackgroundPlayer`.

3B depende de que 3A esté implementada, verificada y con su propio commit; no se implementa 3B si 3A no está cerrada.

Esta etapa reutiliza sin cambios `BackgroundPlayer`, `BackgroundSlot`, `TransitionFrame`, `BackgroundTransitionMode`, `PresentationSession` y `LibraryDatabase`. No se modifica su contrato.

## 2. Alcance

### Incluido

- Importación de un archivo MP4 elegido por el operador, con validación FFprobe antes y después de normalizar.
- Cola de normalización a máster H.264 (hasta 1920×1080, 30 FPS, `yuv420p`, AAC estéreo 48 kHz si hay audio), procesada un job a la vez, únicamente cuando no hay ninguna salida (pública o escenario) abierta.
- Generación bajo demanda de una variante H.264 1280×720/30 a partir del máster, cuando el perfil "Bajo consumo" selecciona un medio que todavía no la tiene.
- Persistencia de medios y trabajos en el mismo `library.db` (`media`, `ffmpeg_jobs`), reutilizando `LibraryDatabase`.
- Recuperación de trabajos interrumpidos por un cierre inesperado del proceso.
- Perfiles de reproducción "Bajo consumo" (usa la variante 720p si existe) y "Alta calidad" (usa siempre el máster hasta 1080p), con aviso de que Alta calidad queda fuera de garantía en el equipo mínimo.
- Activación del bloque "Cola multimedia (etapa 3)" ya reservado en `MainWindow.xaml`, y reemplazo de "Elegir MP4…" por "Importar medio…" + selección desde la biblioteca.
- Gestión segura de procesos externos: `ArgumentList`, sin shell, cancelación, límites de tiempo y tamaño, limpieza de temporales propios en cualquier falla.

### Explícitamente fuera de esta etapa

- Imágenes de fondo estáticas (sólo MP4 en esta etapa; una imagen no necesita FFmpeg y puede resolverse en una etapa posterior con evidencia real de necesidad).
- Deduplicación de medios, streaming, NDI, captura, más de un fondo simultáneo.
- Migraciones de esquema versionadas: se sigue usando `CREATE TABLE IF NOT EXISTS` sobre el mismo `library.db`, sin framework.
- Reintento automático de jobs fallidos (ver sección 5): sólo manual.
- Rediseño general de `MainWindow` más allá de activar el bloque ya reservado y reemplazar el selector de fondo.
- Editor LAN, Supabase, sincronización (etapas 4 y 5).
- Ampliar la prueba física N3060 con un protocolo nuevo: se extiende el protocolo existente en una revisión posterior (ver sección 16), no se crea uno paralelo.

## 3. Arquitectura y responsabilidades

Namespaces nuevos, sin interfaces, sin DI, sin ORM, sin event bus genérico:

```text
src/Renuevo.Presenter/
├── Library/
│   ├── MediaRecord.cs
│   ├── MediaJobRecord.cs
│   └── MediaLibrary.cs
└── Ffmpeg/
    ├── ProcessRunner.cs
    ├── FfmpegTools.cs
    ├── MediaProbe.cs
    ├── MediaImporter.cs
    └── MediaNormalizationQueue.cs
```

- `Library.MediaLibrary`: CRUD/consultas sobre `media`/`ffmpeg_jobs`, mismo patrón que `SongLibrary`/`PlaylistLibrary`/`BibleLibrary` (recibe `LibraryDatabase` por constructor, reutiliza su `Connection`).
- `Ffmpeg.FfmpegTools`: resuelve las rutas absolutas de `ffmpeg.exe`/`ffprobe.exe` embebidos junto al ejecutable (`AppContext.BaseDirectory/tools/ffmpeg/...`). Expone un parámetro de ruta opcional (no una interfaz) para que los tests puedan apuntar a un ejecutable fake — es el único "seam" de esta etapa.
- `Ffmpeg.ProcessRunner`: ejecuta un proceso externo con `ProcessStartInfo.ArgumentList`, drena stdout/stderr de forma asíncrona, soporta cancelación (mata el árbol de procesos) y timeout, devuelve código de salida y las últimas líneas de stderr.
- `Ffmpeg.MediaProbe`: invoca `ffprobe -print_format json` vía `ProcessRunner` y parsea el resultado con `System.Text.Json` (streams de video/audio, duración).
- `Ffmpeg.MediaImporter`: orquesta la importación (copiar a temporal administrado, probe inicial, insertar fila `media`+job, sin tocar el original externo).
- `Ffmpeg.MediaNormalizationQueue`: toma el próximo `ffmpeg_jobs` en `queued` (por `created_at`) sólo cuando no hay ninguna salida abierta; procesa un job a la vez (nunca en paralelo); expone un método directo `NotifyOutputsChanged(bool anyOutputOpen)` que `MainWindow` llama desde el mismo lugar donde ya actualiza `_publicOutput`/`_stageOutput` — no se agrega un bus de eventos genérico para esto.

Ningún trabajo de FFmpeg corre en el hilo de UI: `MediaNormalizationQueue` opera con `Task.Run`/`async` y vuelve al `Dispatcher` sólo para actualizar la lista visible.

## 4. Modelo SQLite y compatibilidad

Se agregan dos tablas a la misma cadena DDL que ya ejecuta `LibraryDatabase` (mismo archivo `library.db`, mismo patrón `CREATE TABLE IF NOT EXISTS`, sin tocar `songs`/`playlists`/`playlist_items`/`bible_versions`/`bible_verses`):

```sql
CREATE TABLE IF NOT EXISTS media (
    id TEXT PRIMARY KEY,
    original_path TEXT NOT NULL,
    master_path TEXT NULL,
    variant_720p_path TEXT NULL,
    has_audio INTEGER NOT NULL DEFAULT 0,
    duration_seconds REAL NULL,
    status TEXT NOT NULL DEFAULT 'pending',
    error_message TEXT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL,
    deleted_at TEXT NULL
);

CREATE TABLE IF NOT EXISTS ffmpeg_jobs (
    id TEXT PRIMARY KEY,
    media_id TEXT NOT NULL REFERENCES media(id),
    kind TEXT NOT NULL,
    state TEXT NOT NULL DEFAULT 'queued',
    attempts INTEGER NOT NULL DEFAULT 0,
    error_message TEXT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_ffmpeg_jobs_state ON ffmpeg_jobs(state);
```

`media.status`: `pending | processing | ready | optimizing | failed` (ver sección 5). `ffmpeg_jobs.kind`: `master | variant_720p`. `ffmpeg_jobs.state`: `queued | running | failed | done`.

Compatibilidad: abrir una base de datos existente (de la etapa 2, sin estas tablas) simplemente agrega las dos tablas nuevas en el próximo `LibraryDatabase.Open` — no requiere migración de datos existentes, no rompe `songs`/`playlists`/Biblias.

## 5. Modelo de estados de la cola

Transiciones:

1. **Importar** → crea `media` (`status=pending`) + `ffmpeg_jobs` (`kind=master`, `state=queued`).
2. **Ninguna salida abierta y la cola está libre** → `MediaNormalizationQueue` toma el job `queued` más antiguo, lo marca `running`, marca `media.status=processing` (si `kind=master`) o deja `media.status=optimizing` (si `kind=variant_720p`, ya estaba `ready`).
3. **Job termina con éxito** → `ffmpeg_jobs.state=done`; si `kind=master`: `media.status=ready`, `master_path` y `has_audio`/`duration_seconds` completos; si `kind=variant_720p`: `media.status=ready`, `variant_720p_path` completo.
4. **Job termina con error** (ffprobe final inválido, ffmpeg exit code distinto de cero, timeout) → `ffmpeg_jobs.state=failed` con `error_message`; si `kind=master`: `media.status=failed`; si `kind=variant_720p`: `media.status` vuelve a `ready` (el máster sigue usable, sólo no hay 720p).
5. **Se abre cualquier salida mientras un job está `running`** → se cancela ese proceso inmediatamente (`Process.Kill(entireProcessTree: true)`), se borra su directorio temporal parcial, el job vuelve a `state=queued` sin incrementar `attempts` (no fue un fallo real, fue una interrupción por prioridad de proyección). `media.status` vuelve a `pending` si el job era `kind=master`, o a `ready` si era `kind=variant_720p` (mismo destino que una falla real de ese job, sección 4-5, porque en ambos casos el máster ya validado sigue intacto y usable). Cumple el criterio "cero procesos FFmpeg mientras alguna salida está activa" de forma literal, no aproximada.
6. **Perfil "Bajo consumo" selecciona un medio `ready` sin `variant_720p_path`** → crea `ffmpeg_jobs` (`kind=variant_720p`, `state=queued`), `media.status=optimizing`. No bloquea la reproducción: mientras tanto se reproduce el `master_path` (ver sección 9).
7. **Reintento manual sobre un `media.status=failed`** → vuelve a crear un `ffmpeg_jobs` `kind=master` `state=queued` (no se reintenta automáticamente; ver sección 2, "Fuera de esta etapa").

No hay reintento automático ni backoff: una falla de FFmpeg suele ser determinística (códec no soportado, archivo corrupto) y reintentar sin cambiar nada no la resuelve.

## 6. Flujo completo de importación

1. Operador hace clic en "Importar medio…" (`MainWindow`, 3B) → `OpenFileDialog` filtrado a `*.mp4`.
2. `MediaImporter.Import(path)` copia el archivo elegido a `media\tmp\{uuid}\original.mp4`. El archivo original externo no se abre nunca más después de esta copia.
3. `MediaProbe` corre FFprobe sobre la copia temporal. Si no hay stream de video, o el contenedor es inválido: se borra `media\tmp\{uuid}\` completo, se muestra el error al operador, no se escribe ninguna fila en `media`.
4. Si es válido: `MediaLibrary.Create` inserta la fila `media` (`status=pending`, `original_path`=nombre/ruta tal como la eligió el operador, sólo para mostrarlo en la lista, nunca se vuelve a leer desde ahí) + la fila `ffmpeg_jobs` `kind=master` `state=queued`.
5. `MediaNormalizationQueue` toma el job en cuanto no hay salidas abiertas (puede ser inmediato).
6. FFmpeg normaliza `media\tmp\{uuid}\original.mp4` → `media\tmp\{uuid}\master.mp4` (ver comandos en la sección 8).
7. `MediaProbe` valida el resultado (resolución ≤1920×1080, códec H.264, `yuv420p`, 30 FPS, AAC si corresponde).
8. Si OK: `File.Move` atómico de `media\tmp\{uuid}\master.mp4` a `media\master\{uuid}.mp4`, se actualiza la fila `media` (`master_path`, `has_audio`, `duration_seconds`, `status=ready`), se borra `media\tmp\{uuid}\` completo, `ffmpeg_jobs.state=done`.
9. Si falla en cualquier paso: `media.status=failed` con `error_message`, se borra sólo `media\tmp\{uuid}\`. El original externo nunca se tocó; no queda ningún archivo huérfano bajo `master\`.

La generación de la variante 720p (sección 5, transición 6) sigue el mismo patrón de temporal→probe→move atómico→limpieza, partiendo del `master_path` ya validado, no del original.

## 7. Estructura de directorios

```text
%LOCALAPPDATA%\Renuevo Presenter\
├── library.db
└── media\
    ├── master\{uuid}.mp4
    ├── variant-720p\{uuid}.mp4
    └── tmp\{uuid}\        (trabajo en curso; nunca sobrevive un job terminado, exitoso o no)
```

Al iniciar la aplicación (`App.OnStartup`), se borra el contenido completo de `media\tmp\` antes de abrir la cola: cualquier carpeta ahí es de un cierre inesperado anterior y no hay forma segura de saber si quedó consistente a medio escribir, así que no se intenta reanudarla — se limpia y el job correspondiente (ver sección 9, recuperación) vuelve a `queued` para reprocesarse desde el original o el máster, según su `kind`.

## 8. Comandos FFprobe/FFmpeg previstos

Todos los comandos se ejecutan con `ProcessStartInfo.ArgumentList` (nunca una cadena de shell interpolada).

**FFprobe (validación inicial y final):**

```
ffprobe -v error -print_format json -show_format -show_streams "<archivo>"
```

Se exige al menos un stream `codec_type=video`. Si existe un stream `codec_type=audio`, `has_audio=true`.

**FFmpeg — normalización a máster** (hasta 1920×1080, sin upscale de un original más chico):

```
ffmpeg -y -i "<origen>" -map 0:v:0 -map 0:a:0? \
  -vf "scale=w=min(iw\,1920):h=min(ih\,1080):force_original_aspect_ratio=decrease" \
  -r 30 -c:v h264_mf -b:v 6M -pix_fmt yuv420p -c:a aac -ar 48000 -ac 2 \
  -movflags +faststart "<destino_temporal>"
```

`-map 0:a:0?` evita error si el original no tiene audio; en ese caso no se agrega pista de audio a la salida.

**FFmpeg — variante 720p** (a partir del máster ya validado, no del original):

```
ffmpeg -y -i "<master>" \
  -vf "scale=1280:720:force_original_aspect_ratio=decrease" \
  -r 30 -c:v h264_mf -b:v 3M -pix_fmt yuv420p -c:a aac -ar 48000 -ac 2 \
  -movflags +faststart "<destino_temporal>"
```

**Corrección post-3A (2026-07-23):** la versión original de esta sección no especificaba `-b:v`. `h264_mf` sin un bitrate explícito cayó a un valor por defecto extremadamente bajo (~250 kbps medidos en máster 1080p30 reales, contra ~7 Mbps de un archivo de referencia de buena calidad), produciendo bloques de compresión visibles y una sensación de movimiento "lento" por la pérdida de detalle temporal. Confirmado con `ffprobe`/inspección visual de un frame extraído de dos másters generados en la prueba manual de 3A. `-b:v 6M` (máster) / `-b:v 3M` (variante 720p) son los valores aprobados para corregirlo; `-b:v 3M` de la variante 720p aplica quedar registrado ya en el diseño para cuando 3B implemente esa generación (todavía no existe código para eso). El fix de `-b:v 6M` en el máster sí aplica sobre código ya mergeado a `main` y debe corregirse antes de seguir.

**Encoder:** `h264_mf` (Media Foundation H.264), preferido explícitamente por la especificación general (sección 4) para evitar depender de un componente GPL. Sin flags de aceleración de hardware especulativas (nada de `-hwaccel`, `_nvenc`, `_qsv`): un único codificador fijo y determinístico.

**Límites** (constantes internas, sin exponer configuración): timeout de 15 minutos por job; tamaño máximo de archivo de entrada de 2 GB, validado antes de encolar (mismo principio que el límite de ZIP de FreeShow, sección 16 de la especificación general).

## 9. Gestión de procesos, cancelación y recuperación

`ProcessRunner`: `ProcessStartInfo { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, ArgumentList = {...} }`. Lee stdout/stderr con tareas asíncronas separadas para evitar el deadlock clásico de buffer lleno; conserva sólo las últimas 50 líneas de stderr para el mensaje de error, no la salida completa. Cancelación: `process.Kill(entireProcessTree: true)`. Al cerrar la aplicación (`App.OnExit`), se cancela cualquier job en curso y se espera brevemente su finalización antes de salir.

Recuperación tras reinicio (`App.OnStartup`, después de abrir `LibraryDatabase`): cualquier `ffmpeg_jobs.state=running` pasa a `queued` (ningún proceso real sobrevive a un reinicio de la app); cualquier `media.status` en `processing`/`optimizing` sin un job `running` asociado vuelve a `pending`/`ready` según corresponda. Se borra `media\tmp\` completo (sección 7) antes de que la cola empiece a tomar trabajos.

## 10. Perfiles 720p/1080p

- **Bajo consumo** (default): reproduce `variant_720p_path` si existe. Si no existe, encola el job bajo demanda (`media.status=optimizing`) y mientras tanto reproduce `master_path` — WPF ya escala 1080p a la resolución de salida sin cambios; lo que gana el perfil una vez que el 720p esté listo es evitar decodificar 1080p la próxima vez que se seleccione ese medio, no un cambio inmediato en la reproducción en curso.
- **Alta calidad**: reproduce siempre `master_path` (hasta 1080p), con una etiqueta estática junto al selector ("Alta calidad: fuera de garantía en el equipo mínimo"), sin diálogo interruptivo.
- Cambiar de perfil no dispara ninguna conversión nueva sobre un máster ya construido; sólo decide qué ruta se le pasa a `BackgroundPlayer`.

## 11. Integración con reproducción, audio, transiciones y blackout

Cero cambios en `BackgroundPlayer`, `BackgroundSlot`, `TransitionFrame`, `BackgroundTransitionMode`: siguen recibiendo una `Uri` de archivo y no conocen perfiles ni la cola. La única integración nueva vive en `MainWindow`: en vez de pasar la ruta que el operador eligió directamente en un `OpenFileDialog`, se resuelve `media.master_path` o `media.variant_720p_path` según el perfil activo y se le pasa al mismo `PlayAsync`/`TransitionToAsync` que ya existe. Blackout, mute, volumen y ambos modos de transición (Compatible/Suave) siguen funcionando exactamente igual, porque nunca supieron de dónde venía el archivo.

## 12. Cambios concretos en MainWindow

- El bloque estático "Cola multimedia (etapa 3)" (`MainWindow.xaml`) se reemplaza por una lista de medios de la biblioteca: nombre original, estado (`Pendiente`/`Procesando`/`Listo`/`Optimizando`/`Error`), mensaje de error visible cuando `status=failed`, botón "Reintentar" visible sólo en ese estado.
- `OnSelectBackground`/"Elegir MP4…" se reemplaza por `OnImportMedia`/"Importar medio…": ya no llama directo a `BackgroundPlayer.PlayAsync`, llama a `MediaImporter.Import(...)` y refresca la lista.
- Se agrega selección desde la lista (clic o doble clic): resuelve la ruta según el perfil activo (sección 10) y llama `BackgroundPlayer.PlayAsync`/`TransitionToAsync`, mismo patrón que hoy usa `OnSelectBackground`.
- Selector de perfil Bajo consumo/Alta calidad (`RadioButton` o `CheckBox`, mismo estilo que `SmoothTransitionCheckBox` existente) con la etiqueta de advertencia de la sección 10.
- `MainWindow` llama `MediaNormalizationQueue.NotifyOutputsChanged(...)` en los mismos puntos donde ya actualiza `_publicOutput`/`_stageOutput` (abrir, cerrar, desconexión de pantalla) — no se agrega ningún mecanismo de notificación nuevo.

No se toca ninguna otra parte del layout de tres columnas ya existente.

## 13. Errores visibles para el operador

- Import rechazado por FFprobe inicial: `MessageBox` inmediato con el motivo (sin stream de video, códec no reconocible, archivo corrupto, excede el tamaño máximo).
- Job de máster fallido: el medio queda en la lista con estado `Error` y el mensaje (últimas líneas de stderr); botón "Reintentar" visible sólo ahí.
- Job de variante 720p fallido: el medio vuelve a `Listo` (el máster sigue usable); se indica junto al ítem que la variante 720p no está disponible y por qué, sin bloquear el perfil "Alta calidad".

## 14. Seguridad

- Todo proceso externo usa `ProcessStartInfo.ArgumentList`; nunca se arma un comando como cadena de shell.
- Las rutas de trabajo (`tmp`, `master`, `variant-720p`) siempre las genera la aplicación con un UUID; el nombre/ruta que el operador eligió en el `OpenFileDialog` se usa sólo para leer el contenido una vez y para mostrarlo en la lista, nunca se vuelve a escribir ahí.
- Límite de tamaño de archivo de entrada (2 GB) validado antes de encolar.
- Límite de tiempo por job (15 minutos), con cancelación explícita si se excede.
- No se agrega ningún puerto de red ni proceso hijo persistente: FFmpeg/FFprobe corren y terminan por invocación puntual.
- Una falla en cualquier paso sólo elimina temporales administrados por la propia aplicación (`media\tmp\{uuid}\`); el original externo del operador nunca se modifica ni se borra.

## 15. Verificación automatizada, manual y física

**Automatizada — rápida, sin FFmpeg real:** `ProcessRunner` se prueba contra un ejecutable de prueba mínimo (un fake pequeño committeado en fixtures que simula éxito, fallo, timeout y mucho stdout/stderr), no contra el FFmpeg real embebido — sin mocks del `Process` de .NET, sólo un seam de ruta de ejecutable (sección 3). Estados y transiciones de `media`/`ffmpeg_jobs` se prueban con SQLite real (mismo patrón TDD que `SongLibrary`/`PlaylistLibrary`). La recuperación tras reinicio se prueba insertando una fila `running` a mano, reabriendo `LibraryDatabase`/`MediaLibrary`, y confirmando que vuelve a `queued`.

**Opcional con FFmpeg real:** un test separado, marcado para excluirse de la corrida rápida por defecto, que invoca el FFmpeg/FFprobe reales embebidos contra un video fixture pequeño, para confirmar que los comandos previstos (sección 8) producen el resultado esperado. Requiere los binarios reales presentes localmente; se documenta cómo obtenerlos para correr esta prueba puntual, sin commitear binarios de FFmpeg en el repositorio de tests.

**Manual:** importar un video real con las salidas cerradas y confirmar que el job corre y termina en "Listo"; abrir una salida mientras un job está corriendo y confirmar que se cancela y vuelve a "Pendiente" sin corromper el máster ya existente de otros medios; reproducir el medio importado; cambiar de perfil y confirmar que la variante 720p se genera bajo demanda; forzar un archivo inválido y confirmar el mensaje de error.

**Física (N3060):** no se crea un protocolo nuevo. Se extiende `docs/testing/n3060-prototype-acceptance.md` en una revisión posterior, una vez que 3A y 3B estén implementadas y exista al menos un medio importado real para probar en el equipo mínimo (ver gate, sección 16).

## 16. Gate N3060

Ninguna decisión de esta especificación depende de un resultado físico todavía no obtenido: el esquema, los comandos, el flujo y la cola se implementan y verifican por build/test en cualquier máquina Windows con el SDK y los binarios de FFmpeg embebidos.

Queda explícitamente condicionado a la prueba física del equipo mínimo (no se declara terminado ni aprobado para uso en vivo antes de esa evidencia):

- Que el perfil "Bajo consumo" con el pipeline de conversión ya integrado siga cumpliendo los objetivos de rendimiento de la sección 17 de la especificación general (RAM, FPS, cambio <100 ms) en el Celeron N3060 real.
- Que el tiempo de conversión de un video típico de iglesia sea aceptable en ese hardware; si resulta excesivo, ajustar el timeout o los parámetros de encoding es una decisión a tomar con evidencia real de esa prueba, no antes.
- Que la generación bajo demanda de la variante 720p no interfiera con una proyección en curso si el operador cambia de perfil durante el servicio (la sección 5 ya lo previene por diseño — cero jobs mientras hay salida activa — pero la confirmación física queda pendiente).

## 17. Decisiones aprobadas

1. **Distribución de FFmpeg/FFprobe:** binarios incluidos junto al ejecutable (`tools/ffmpeg/`), no instalación externa ni ruta configurable.
2. **Alcance:** dividido en 3A (importación, biblioteca, cola) y 3B (perfiles, reproducción, UI), con planes separados y secuenciados; 3B no arranca sin 3A cerrada.
3. **Persistencia:** tablas `media`/`ffmpeg_jobs` en el mismo `library.db`, sin base separada ni framework de migraciones.
4. **Archivos administrados:** subcarpetas bajo `%LOCALAPPDATA%\Renuevo Presenter\media\` (`master`/`variant-720p`/`tmp`), sin ruta configurable por el operador en esta etapa.
5. **Generación de la variante 720p:** bajo demanda (job separado cuando el perfil "Bajo consumo" la necesita), no al importar.
6. **"Proyección activa":** cualquier salida (pública o escenario) abierta, sin importar si hay video reproduciéndose en ese instante.
7. **Reintentos:** manuales únicamente, sin backoff automático.
8. **Forzar máster 1080p:** permitido (ya aprobado en la especificación general), advertido con una etiqueta estática, sin diálogo interruptivo.
9. **Selector de fondo:** "Elegir MP4…" se reemplaza por "Importar medio…" + selección desde la biblioteca ya normalizada; no queda ningún camino que reproduzca un archivo crudo sin pasar por FFprobe/la cola.
