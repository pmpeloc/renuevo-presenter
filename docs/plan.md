# Plan de implementación — Renuevo Presenter v2

Fuente de verdad de diseño: `docs/decisions.md` (los 4 tópicos cerrados el
2026-08-22). Este plan se ejecuta en orden; cada etapa termina solo cuando
su criterio de verificación pasó en la sesión (build + tests ejecutados,
resultado registrado en `progress.md`). Commits locales por etapa; nunca
`git push`.

## Etapa 0 — Esqueleto y toolchain

Estructura del repo: `src/host/` (app .NET 10: WinForms + ASP.NET Minimal
API en el mismo proceso), `src/ui/` (SolidJS + TypeScript + Vite, una sola
app), `tests/host/` (xUnit), tests de UI con vitest dentro de `src/ui/`.
Solución, `global.json`, `.editorconfig`, `.gitignore` completo.

**Verificación**: `dotnet build` y `dotnet test` en verde; `npm run build`
y `npx vitest run` en verde; `git diff --check` limpio.

## Etapa 1 — Servidor embebido y ventanas

Host WinForms con WebView2 cargando `http://127.0.0.1:<puerto>`. El
servidor in-process sirve los estáticos de la UI compilada y `/healthz`.
Asignación de monitores recordada en config local; ventanas de salida
fullscreen sin borde en su monitor; si falta un monitor, esa salida no se
abre y se avisa. Modo dev contra el server de Vite.

**Verificación**: la app arranca y muestra la UI en la ventana del
operador; tests de servidor (estáticos + healthz) y de lógica de
asignación de monitores en verde.

## Etapa 2 — ProjectionState y salidas

`ProjectionState` (ítem/slide actual con texto resuelto, siguiente,
fondo, flags negro/limpiar, tema) emitido completo por WebSocket en cada
cambio; render idempotente. Renderizador de slides único (salida pública,
previews, miniaturas): posición arriba/medio/abajo, caja negra
conmutable, letra blanca, autoajuste al espacio (el tamaño configurado es
el máximo). Salida de escenario: actual + siguiente + reloj. Botones de
pánico. Avance por clic y flechas.

**Verificación**: vitest del renderizador y el autoajuste; Playwright con
screenshots de `/output/public` y `/output/stage` en los estados clave
(normal, negro, limpiar, posiciones, caja on/off); latencia operador →
salida medida y registrada.

## Etapa 3 — SQLite, canciones, servicio y editor

SQLite local. `songs` (uuid, título, slides de texto plano, updated_at,
deleted_at). API REST CRUD + búsqueda en vivo por título y letra
(insensible a mayúsculas y acentos). Editor bloc de notas con doble vista
(texto | slides renderizados), responsivo, marca visual en slides de más
de 3 líneas; guardar = solo título + letra. Lista de SERVICIO local
(agregar arrastrando, reordenar, quitar de a uno, vaciar). Snapshot al
poner en vivo + cartel "versión más nueva" con Actualizar (mantiene
posición; slide eliminado cae al anterior).

**Verificación**: tests xUnit de CRUD, búsqueda y snapshot; vitest de la
separación texto→slides; Playwright del flujo completo: crear canción →
buscarla → arrastrar al servicio → poner en vivo → editar → Actualizar.

## Etapa 4 — Importadores FreeShow y biblias

Importador FreeShow re-ejecutable (descarta etiquetas de sección → slides
planos), probado contra el catálogo real
(`C:\Users\pmpel\Downloads\El Renuevo - FreeShow\Shows`, 537 archivos,
solo lectura). Importador Beblia XML (sin DTD/entidades externas) para
RVR1960, NTV, NVI y TLA (archivos en Descargas), con tabla propia de
nombres y abreviaturas de libros en español. UI de Biblias completa:
chips de versión (conservan pasaje), select libro→capítulo, búsqueda
libre por referencia o texto, grilla de versículos, versículo grande +
referencia/versión chica con autoajuste.

**Verificación**: importación del catálogo completo con conteo de
canciones importadas/salteadas registrado; conteos por versión de biblia
(66 libros, versículos por libro espot-checkeados); Playwright de
búsqueda por referencia y por texto; ningún archivo del usuario
modificado ni copiado al repo.

## Etapa 5 — Medios, cola FFmpeg y fondos

FFmpeg descargado a carpeta de herramientas local (fuera del repo).
Panel de medios (pestañas Videos/Imágenes, botón + drag&drop). Cola de
ingesta persistida en SQLite: video → x265 CRF 22 máx 1080p30 AAC 128k
(fallback H.264 si no hay soporte HEVC), imagen → WebP q82 1920px; hash
del original para no reprocesar; progreso visible por WebSocket; cola
pausada mientras haya proyección activa. Fondo al vuelo con clic
(video en loop con audio), marca EN USO.

**Verificación**: tests de la cola (orden, pausa con proyección activa,
dedupe por hash); conversión real de un video y una imagen de muestra con
FFmpeg verificando parámetros de salida; Playwright del panel con
progreso.

## Etapa 6 — PPTX

Botón "Agregar PPTX" en el servicio (archivo queda local). Al importar:
export de diapositivas a imágenes vía PowerPoint COM (para la grilla del
operador y el fallback). En vivo: slideshow real de PowerPoint vía COM en
ventana sin borde sobre el monitor público, avance desde la app.
Escenario: plan A captura de la ventana (Windows.Graphics.Capture) +
reloj superpuesto; si tironea en esta máquina, plan B imagen fija +
reloj. Pestaña Presentaciones con la grilla.

**Verificación**: un pptx real con video embebido: se agrega, exporta
stills, se proyecta con animaciones, avanza/retrocede desde el operador y
desde teclado; escenario muestra espejo + reloj con rendimiento aceptable
en esta máquina (o fallback documentado); al salir, PowerPoint queda
cerrado.

## Etapa 7 — Remoto móvil y editor LAN

Servidor escuchando en la LAN. Código de iglesia requerido una vez por
dispositivo (recordado). Ruta `/remote`: vista móvil simplificada
(chips de servicio, grilla 2 columnas, búsqueda de pasaje, pánico,
Anterior/Siguiente grande). Ruta `/editor`: solo CRUD de canciones.

**Verificación**: tests del gate de acceso (sin código no lee ni
escribe); Playwright con viewport móvil del remoto operando la proyección
y del editor creando una canción; verificación desde otro dispositivo
real en la LAN si está disponible.

## Etapa 8 — Sincronización Supabase — BLOQUEADA

Requiere del dueño: proyecto Supabase creado, URL + clave anónima, código
de iglesia definido. Luego: esquema Postgres + políticas por código,
pull delta + Realtime, cola de push, conflictos lado a lado ("la mía" /
"la otra"), descarga de medios por hash a caché, biblias por Storage,
sync de fuente/tamaño/posición. Hasta entonces esos ajustes viven solo en
local.

**Verificación**: dos instancias locales apuntando al mismo proyecto:
alta en una aparece en la otra; conflicto forzado se resuelve por
operador; sin internet todo sigue operativo.

## Etapa 9 — Velopack, HEVC y cierre

Chequeo de soporte HEVC al arrancar (fallback H.264 informado).
Instalador Velopack self-contained con FFmpeg y bootstrapper WebView2;
auto-update desde GitHub Releases aplicado solo al reiniciar. Métricas
finales sobre la app real: arranque < 3 s, 60 FPS con cruce de video,
latencia operador → salida < 1 frame.

**Verificación**: instalador generado e instalado en esta máquina desde
cero; métricas registradas en `progress.md`.
