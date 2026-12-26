# Progreso — Renuevo Presenter v2

Registro por etapa (ver `docs/plan.md`). Cada cierre incluye la evidencia
de verificación ejecutada en la sesión.

## 2026-08-22 — Arranque de implementación

- Fase de diseño cerrada (`docs/decisions.md`, tópicos 1-4).
- `docs/plan.md` creado con etapas 0-9 y criterios de verificación.

## Etapa 0 — Esqueleto y toolchain — CERRADA (2026-08-22)

- `src/host` (WinForms net10.0-windows), `tests/host` (xUnit,
  net10.0-windows con referencia al host), `RenuevoPresenter.slnx`,
  `global.json` (SDK 10, rollForward latestFeature), `.editorconfig`,
  `.gitignore`.
- `src/ui`: SolidJS + TS + Vite + vitest (entorno node explícito porque
  vite-plugin-solid fuerza jsdom, que no está instalado ni hace falta aún).
- Verificación ejecutada: `dotnet build` 0 errores; `dotnet test` 1/1;
  `npm run build` OK (dist generado); `vitest run` 1/1; `git diff --check`
  limpio.

## Etapa 1 — Servidor embebido y ventanas — CERRADA (2026-08-22)

- `AppServer` (ASP.NET Minimal API in-process): estáticos de `src/ui/dist`,
  `/healthz`, fallback SPA a index.html, puerto fijo 7777 (efímero si está
  ocupado) para que la URL LAN sea estable.
- `MonitorAssignment.Plan`: lógica pura testeada — sin config usa los
  monitores no primarios (público primero, escenario segundo); un
  dispositivo configurado ausente se reporta como faltante, nunca se
  reasigna en silencio.
- `WebWindow` (WinForms + WebView2, entorno compartido): operador
  maximizado, salidas sin borde fullscreen en su monitor. `LocalConfig`
  JSON en %APPDATA%. Modo dev vía `RENUEVO_UI_DEV_URL`.
- TDD: RED registrado (CS0246/tipos inexistentes al compilar los tests
  nuevos), GREEN 9/9.
- Humo sobre la app real: exe lanzado, `/healthz` 200 "ok", `/operator`
  200; con el segundo monitor apagado el título mostró "sin monitor para:
  Public" (comportamiento esperado validado en vivo). Prueba con el
  segundo monitor encendido pendiente para cuando esté conectado.
- Suite completa: dotnet 9/9, vitest 1/1, `git diff --check` limpio.

## Etapa 2 — ProjectionState y salidas — CERRADA (2026-08-22)

- Host: `ProjectionService` (snapshot `LiveItem`, next/prev/goto con
  clamp, negro/limpiar, `DisplaySettings` posición/caja/fuente/tamaño;
  referencia por slide para biblia). API REST
  `/api/projection/{live,next,prev,goto,black,clear,display}` y WebSocket
  `/ws` que emite el estado completo en cada cambio (canal por conexión).
  DisplaySettings persisten en LocalConfig. Modo `--server-only` +
  `RENUEVO_PORT` para E2E.
- UI: renderizador único `SlideView` (posición arriba/medio/abajo, caja
  negra conmutable, letra blanca, autoajuste por búsqueda binaria
  `fitFontSize` — el tamaño configurado en vh es el máximo), salida
  pública (negro tapa, limpiar oculta texto), escenario (actual +
  siguiente + reloj naranja; ignora negro/limpiar: los músicos siguen
  viendo), operador básico (estado, pánico, posición, caja, flechas del
  teclado). Outfit empaquetada local (woff2 latin + latin-ext): la
  proyección no depende de internet. Decisión menor tomada: el escenario
  no obedece negro/limpiar.
- TDD: RED registrado (CS0234 tipos de Projection inexistentes; vitest
  "Cannot find module './fit'"), GREEN host 20/20, vitest 5/5.
- Playwright (chromium, host real `--server-only` en :7788): 9/9 con
  screenshots (normal, negro, sin caja, posiciones, biblia con
  referencia, escenario) revisados visualmente. **Latencia API→render
  medida: 14 ms.**
- Suite completa: dotnet 20/20, vitest 5/5, Playwright 9/9,
  `git diff --check` limpio.

## Etapa 3 — SQLite, canciones, servicio y editor — CERRADA (2026-08-22)

- Host: `Database` (SQLite WAL en %APPDATA%, ruta por `RENUEVO_DB` para
  tests), `SongStore` (CRUD con borrado lógico, búsqueda por título y
  letra insensible a mayúsculas/acentos con ranking título-primero,
  evento Changed) y `ServiceStore` (agregar/quitar/vaciar/reordenar).
  API REST `/api/songs` y `/api/service`; el alta al servicio resuelve el
  título real de la canción. WS ahora emite sobres tipados
  (`projection` / `songs` / `service`) vía Hub multi-cliente.
  `ProjectionState` lleva itemId y la lista completa de slides (la grilla
  y el remoto renderizan del estado); `live` acepta índice inicial.
- UI: `splitSlides` (línea en blanco = slide) y `matchIndex` (Actualizar
  mantiene posición; slide eliminado cae al anterior que sobreviva) con
  TDD. Editor bloc de notas con doble vista y aviso naranja en slides de
  más de 3 líneas; guardar = solo título + letra. Operador completo:
  servicio (click proyecta-selecciona, × por ítem, Vaciar en dos toques,
  reorden drag & drop), buscador con filtrado en vivo, grilla clickeable
  con EN VIVO, banner "versión más nueva" → Actualizar, previews de
  salida pública y escenario.
- Bug encontrado por screenshot y corregido con test de regresión: el
  banner aparecía al proyectar una canción recién creada (el efecto
  comparaba contra itemId reactivo; fix con `untrack` — solo eventos de
  canciones lo encienden).
- TDD: RED registrados (CS0234 Data inexistente; vitest módulos
  './slides' inexistentes), GREEN en cada paso.
- Suite completa: dotnet 35/35, vitest 13/13, Playwright 12/12 en serie
  (workers:1 por estado compartido; DB e2e aislada), screenshots del
  operador revisados, `git diff --check` limpio.

## Etapa 4 — Importadores FreeShow y biblias — CERRADA (2026-08-22)

- `FreeShowImporter`: parsea `.show` (JSON [id, show]) respetando el orden
  de `layouts[activeLayout]` y expandiendo children; descarta etiquetas de
  sección; importación re-ejecutable con dedupe por título normalizado y
  un solo aviso WS al final (sin ráfaga de 537 eventos).
- `BibleImporter` (Beblia XML, DTD prohibido, transacción, re-ejecutable) +
  `BibleStore` (versiones, libros con nombre español de tabla propia
  `BibleBooks` 1-66 con abreviaturas, versículos, búsqueda por referencia
  "juan 3:16"/"jn 3 16"/"1 corintios 13" o por texto sin acentos).
- API `/api/bibles/*` y `/api/import/{freeshow,bible}`; panel Importar en
  la UI. Pestaña Biblias completa: chips de versión (cambiar conserva el
  pasaje y re-proyecta el capítulo en vivo en la versión nueva), selects
  libro/capítulo, búsqueda con salto por referencia y lista de
  coincidencias por texto, grilla de versículos con referencia, EN VIVO.
- **Migración real ejecutada contra la biblioteca definitiva**: FreeShow
  536/537 canciones importadas (1 error legítimo: `NADA MAS, NADA
  BASTARA.show` está vacío en origen — un slide sin texto); biblias
  RVR1960 31104, NTV 31064, NVI 31127, TLA 26541 versículos; las 4 con 66
  libros y Salmos 150 capítulos; Juan 3:16 verificado textual. Archivos
  del usuario solo leídos; nada copiado al repo.
- Bug visual corregido: selects de libro/capítulo se renderizaban antes de
  cargar opciones y mostraban el valor equivocado (gate con Show).
- Nota PS 5.1: Invoke-RestMethod con acentos requiere body en bytes UTF-8
  (los primeros POST de NTV/NVI/TLA fallaron con 400 por Latin-1).
- TDD: RED registrado (CS0234 Import inexistente), GREEN 46/46; un fixture
  de test corregido (slide huérfano sin padre no es alcanzable, igual que
  en FreeShow real).
- Suite completa: dotnet 46/46, vitest 13/13, Playwright 16/16 con
  screenshots revisados, `git diff --check` limpio.

## Etapa 5 — Medios, cola FFmpeg y fondos — CERRADA (2026-08-22)

- FFmpeg 9.0.1 essentials descargado a `tools/ffmpeg` (gitignored; el
  instalador lo empaquetará en etapa 9).
- `MediaStore` (hash único, estados pending/processing/ready/error) +
  `IngestQueue` (FIFO en background, pausada con proyección activa,
  errores no frenan la cola) + `MediaConverter` real: video →
  x265 CRF 22 máx 1080p30 AAC 128k con `-tag:v hvc1` (H.264 mientras la
  máquina no confirme HEVC — default seguro, la página reporta
  `canPlayType` a `/api/system/hevc` y queda en config), imagen → WebP
  q82 lado mayor 1920, miniatura jpg para videos, progreso parseado del
  stderr y difundido por WS (throttle 400 ms). Argumentos siempre
  separados (ArgumentList), sin shell.
- API: `/api/media` (list), `/api/media/upload` (multipart, dedupe por
  SHA-256, original borrado tras convertir), `/api/projection/background`
  (fondo al vuelo por mediaId, null lo quita), estáticos en `/media`.
- UI: footer con pestañas Videos/Imágenes, agregar + drag&drop, progreso
  visible, EN USO, clic proyecta/quita fondo; salida pública renderiza
  video en loop con audio (autoplay habilitado por argumento de WebView2)
  o imagen; preview del operador muestra el fondo; caja FONDO ACTUAL con
  Quitar.
- Bug real encontrado por E2E y corregido en la causa: el gate de
  "proyección activa" usaba `ItemId` (que puede ser null con ítems sin
  id); ahora usa `SlideIndex >= 0 && !Black`. Fix adicional:
  `RENUEVO_MEDIA` relativa rompía PhysicalFileProvider (GetFullPath).
- TDD: RED registrados (CS0234 Media inexistente), GREEN 56/56 incluyendo
  conversión real verificada con ffprobe (h264+aac, webp 1920px,
  miniatura, progreso creciente).
- Pendiente físico para la mañana: ver el video de fondo reproduciéndose
  con audio en la app real (el Chromium de Playwright no trae códecs
  h264; las aserciones cubren elemento/src/loop).
- Suite completa: dotnet 56/56, vitest 13/13, Playwright 19/19,
  `git diff --check` limpio.

## Etapa 6 — PPTX — CERRADA con pendientes físicos (2026-08-22)

- `PowerPointController` (COM en hilo STA propio, dynamic binding):
  exporta diapositivas a PNG con instancia descartable (fix: un POWERPNT
  quedaba huérfano si el host moría; ahora exportar abre y cierra su
  propia instancia, y la persistente existe solo durante un slideshow) y
  maneja el slideshow real: kiosco (`ppShowTypeKiosk`, ni clics ni teclas
  en la ventana; manda el operador), posicionado en puntos sobre los
  bounds del monitor público (conversión px→pt por DPI), `GotoSlide`
  sigue al estado; pantalla negra o cambiar de ítem cierra el show.
- API: `/api/pptx/upload` (multipart, hash, export de stills, alta en
  SERVICIO), `/api/pptx/{hash}` (stills), `/api/projection/pptx`
  (en vivo por índice). Archivos en %APPDATA%/pptx, solo local (no sync).
- UI: botón "+ Agregar PPTX" funcional, pestaña Presentaciones con grilla
  de stills y EN VIVO, click servicio-pptx selecciona y cambia de
  pestaña; salida pública muestra el still (capa base bajo la ventana COM
  real), escenario muestra still + reloj (plan B de la decisión), previews
  del operador muestran la diapositiva. Miniatura de video: `-ss 0.5`
  (con 1 s de video, `-ss 1` no tenía frame).
- Test de integración COM real: pptx generado programáticamente → 3 PNG.
  E2E: subir pptx (fixture generado con PowerShell+COM, cacheado) →
  servicio → grilla → en vivo 2/3 → still en pública y escenario con
  reloj. Sin procesos POWERPNT residuales tras la suite.
- **Pendientes físicos para la mañana (no verificables sin pantalla)**:
  (1) slideshow COM real posicionado en el monitor público con avance
  desde el operador; (2) pptx del usuario con videos embebidos; (3) plan A
  del escenario (espejo por captura de ventana + reloj) NO implementado
  aún — hoy corre el plan B (still + reloj); si el espejo vivo se quiere,
  es trabajo de una sesión próxima con prueba física.
- Suite completa: dotnet 57/57, vitest 13/13, Playwright 20/20,
  `git diff --check` limpio.

## Etapa 7 — Remoto móvil y editor LAN — CERRADA (2026-08-22)

- `AccessGate` (lógica pura testeada): loopback siempre entra; desde la
  LAN solo con la cookie del código de iglesia; sin código configurado la
  LAN queda negada por defecto; se protege solo /api y /ws (los estáticos
  pasan para poder mostrar la pantalla de código); /api/auth siempre
  alcanzable. El server escucha en 0.0.0.0 cuando hay auth configurado.
- API: `/api/auth` (valida código, cookie 5 años), `/api/system/info`
  (código configurado + URLs LAN reales), `/api/system/church-code`
  (definir/cambiar código, solo desde el equipo local).
- UI: pantalla de código (una vez por dispositivo), `/remote` (vista
  móvil: chips de servicio que ponen en vivo, búsqueda de pasaje que
  proyecta directo, grilla 2 columnas del ítem en vivo — texto o stills
  pptx —, pánico y Anterior/Siguiente grande), `/editor` (solo CRUD de
  canciones, mismo editor bloc de notas), panel Ajustes en el operador
  (código de iglesia + URLs para el celular).
- E2E (viewport 390x844): remoto pone canción en vivo, navega por chips/
  botones/tap, proyecta "jn 3 17" buscado, pánico activo; editor LAN crea
  canción y aparece en la búsqueda. Screenshots revisados contra mockup.
- Pendiente físico: probar desde un celular real en el wifi (regla de
  firewall de Windows para el puerto 7777 probablemente necesaria; el
  instalador la agregará en etapa 9).
- Suite completa: dotnet 62/62, vitest 13/13, Playwright 23/23,
  `git diff --check` limpio.

## Fin de la sesión nocturna (2026-08-22, madrugada)

- **Etapas 0 a 7 cerradas** en una sola sesión. Etapa 8 (Supabase)
  BLOQUEADA esperando del dueño: proyecto creado + URL + clave anónima
  (guía lista en `docs/supabase-setup.md`, ~10 min). Etapa 9 (Velopack,
  instalador, métricas finales) pendiente; requiere además la prueba
  física con dos monitores.
- Humo final sobre la app real completa: arranque hasta servidor listo en
  **1,14 s** (objetivo < 3 s), biblioteca real accesible (536 canciones +
  4 biblias), URL LAN detectada (http://192.168.100.33:7777), aviso de
  monitor faltante correcto (el segundo monitor estaba apagado).
- **Checklist físico para la mañana (necesita a alguien frente a las
  pantallas)**:
  1. Encender el segundo monitor y abrir la app: la salida pública debe
     aparecer fullscreen; proyectar una canción con fondo de video y
     verificar reproducción fluida con audio.
  2. Configurar el código de iglesia en Ajustes y entrar desde el celular
     a /remote (si no conecta, falta la regla de firewall del puerto
     7777: `netsh advfirewall firewall add rule name="Renuevo" dir=in
     action=allow protocol=TCP localport=7777`).
  3. Subir un pptx real con video embebido: grilla de stills + slideshow
     de PowerPoint sobre el monitor público con avance desde el operador.
  4. Revisar el catálogo importado (536 canciones; `NADA MAS, NADA
     BASTARA` vino vacío de FreeShow y hay que cargarle la letra).
- Nada quedó a medias dentro de las etapas cerradas; los pendientes
  físicos y el plan A del escenario pptx (espejo en vivo por captura)
  están anotados en sus etapas.

## Etapa 9 — Instalador y auto-actualización — CERRADA en lo verificable (2026-08-22)

- Velopack integrado (`VelopackApp.Build().Run()` primero en Main),
  `AppUpdater`: chequeo al arrancar y por hora, descarga en background,
  aplica SOLO al reiniciar; versión y "actualización lista" visibles en
  Ajustes vía /api/system/info. Fuente: `UpdateUrl` del config (hoy la
  carpeta releases local de esta máquina) o GitHub Releases por defecto.
- `scripts/release.ps1 -Version X`: UI + publish self-contained win-x64 +
  wwwroot + FFmpeg empaquetados con vpk. **Ciclo real verificado en esta
  máquina**: Setup 0.1.0 instalado en %LOCALAPPDATA% → detectó 0.1.1 →
  delta de 0,1 MB (full 138 MB) descargado → aplicado al reiniciar →
  corriendo 0.1.1. Guía en `docs/release.md`.
- PWA-lite para el celular: manifest + íconos + theme-color; se agrega a
  la pantalla de inicio desde el menú de Chrome. Instalación PWA plena
  requeriría HTTPS (pendiente si el dueño lo quiere con su dominio).
- Ronda 3 de feedback físico en el mismo commit anterior; ronda 4:
  PowerPoint re-oculto en cada avance de diapositiva (ícono en la barra
  de tareas), acceso directo del escritorio ahora lo maneja Velopack.
- Pendientes fuera de mi alcance: publicar el primer release en GitHub
  (acción del dueño, guía lista), regla de firewall para el remoto si
  Windows la pide, confirmación física de 60 FPS con video (la latencia
  medida es 7-14 ms y el arranque 1,14 s, ambos dentro de objetivo).

## Etapa 8 — Sincronización Supabase — CERRADA (2026-08-22)

- Proyecto Supabase creado por el dueño y verificado de punta a punta
  (REST y Storage escriben solo con el código de iglesia en
  `x-church-code`; sin código, rechazado). Correcciones a la guía de
  setup descubiertas en vivo: grants de tabla al rol `anon`, función
  `has_church_code()` con `security definer`, y políticas de Storage por
  interfaz (el SQL directo da "must be owner"). Credenciales solo en la
  config local, nunca en el repo.
- `SyncEngine` con TDD (12 tests, transporte falso): push de cambios
  locales (columna `dirty`; el catálogo pre-existente nace dirty y migra
  solo), pull incremental por `updated_at` con marca de agua, detección
  de conflicto por base optimista (PATCH condicionado a
  `updated_at=eq.base`), conflictos guardados para decisión del operador
  (nunca sobrescritura silenciosa), borrado lógico bidireccional, medios
  por hash (subida del convertido + miniatura, descarga a caché) y
  ajustes de pantalla (fuente/tamaño/posición) por `app_settings`.
  Biblias: `BibleExporter` reconstruye el XML Beblia desde SQLite y lo
  sube a Storage; la otra instancia lo descarga e importa con el
  importador existente.
- `SupabaseTransport` real (PostgREST + Storage, args separados, Prefer
  merge-duplicates/return=representation, marcas de agua canónicas del
  servidor). Bucle cada 30 s + poke inmediato en cada cambio local.
  `RENUEVO_NO_SYNC` para E2E (jamás tocan el Supabase real).
- UI: indicador de sync en la columna del servicio (Sincronizado ·
  hace X / Sin conexión · N pendientes) y panel de conflictos lado a
  lado ("esta computadora" / "la otra versión").
- **Bug real encontrado y corregido en la causa**: Postgres canonicaliza
  uuid con guiones y los ids locales van sin guiones → el pull duplicaba
  el catálogo entero (verificado: 536→1073). Fix: normalización en el
  único borde con el remoto (`Undash` en el transporte); limpieza
  puntual de la biblioteca real (1073→536) y re-pull completo validado
  sin duplicados.
- **Verificación real con dos instancias contra el Supabase del dueño**:
  migración inicial subió 536 canciones + 4 biblias; instancia B vacía
  recibió todo (mismas búsquedas, Juan 3 con 36 versículos — roundtrip
  XML validado con datos reales); alta en B llegó a A; edición
  concurrente produjo exactamente 1 conflicto en B con ambas versiones
  intactas; "quedarme con la mía" en B se impuso y A la recibió; borrado
  en A ocultó la canción en B; cambio de posición/caja en A se aplicó en
  B. Realtime quedó como polling de 30 s + poke (la decisión pedía
  Realtime; con RLS por header los eventos postgres_changes no son
  visibles para anon — si 30 s no alcanza en la práctica, se agrega un
  canal broadcast como nudge).
- Pendiente de observación natural: primer medio (video/imagen) subido
  con sync activa — la lógica está cubierta por tests, falta verla con
  un archivo real.
- Suite completa: dotnet 74/74, vitest 13/13, Playwright 23/23,
  `git diff --check` limpio.

## Bug real: videos sincronizados en negro en la segunda compu (2026-09-19)

- Causa raíz: la compu principal tiene HEVC y sube los videos en x265; la
  segunda no tiene "HEVC Video Extensions", WebView2 no decodifica y el
  `<video>` queda negro sin error. La sync estaba bien (8 de 9 mp4 locales
  son hvc1, verificado con ffprobe).
- Fix en la causa: `MediaStore.ApplyRemote` registra los videos bajados
  como `pending`; la cola, sin original, llama a
  `MediaConverter.EnsurePlayableAsync` (ffprobe; si es HEVC y la máquina
  no lo soporta, recodifica a H.264 en el mismo archivo, con vuelta atrás
  si falla). Al arrancar sin HEVC, `RequeueReadyVideos` re-verifica los
  videos ya descargados: la compu afectada se arregla sola al actualizar.
- Tests nuevos: ApplyRemote video/imagen, RequeueReadyVideos, HEVC→H264
  real con FFmpeg, H.264 intacto. Suite dotnet 83/83, `git diff --check`
  limpio. Release 0.1.16.

## Feature: presentaciones HTML con vista moderador (2026-10-10)

- Spec: `docs/superpowers/specs/2026-10-10-deck-html-moderador-design.md`.
  Contrato del deck: carpeta autocontenida, `section.slide` con
  `aside.notes` (apunte del bosquejo) y `#N` + `hashchange`.
- Operador: "+ Agregar presentación HTML (carpeta)". El cliente extrae las
  notas y el host copia la carpeta por contenido a `decks\{sha256}`
  (snapshot) y la sirve en `/decks`. Rutas con `..` o raíz se rechazan.
- En vivo: kind `html`, con `ItemUrl` en el estado. La salida pública usa
  un iframe `sandbox="allow-scripts"` (origen opaco).
- Remoto: con un deck en vivo pasa a vista moderador (diapositiva actual,
  apunte con autoajuste de letra y tira de miniaturas). El escenario
  muestra el apunte.
- Probado con el deck real de Las 5 Solas (43 diapositivas). Suite:
  dotnet 91/91, vitest 17/17, Playwright 25/25 y `git diff --check`
  limpio.

## Feature: carpetas, eliminar y panel de medios redimensionable (2026-11-17)

- Pedido del dueño. Panel de medios: carpetas a la izquierda (crear,
  renombrar, subir/bajar, borrar), lista vertical (antes scroll horizontal),
  botón eliminar por miniatura y borde superior arrastrable para estirar o
  achicar el panel (alto guardado por equipo en `prefs`).
- **Eliminar = solo en esta compu** (decisión del dueño): `media.removed`
  queda como lápida; `GetByHash` la sigue viendo, así la sync no vuelve a
  bajar el archivo y la nube/otra compu no se tocan. Volver a subir el mismo
  archivo lo revive. Lo que está al aire o en `processing` no se elimina
  (409).
- **Carpetas sincronizadas** (decisión del dueño) sin tabla nueva en
  Supabase: un documento `media_folders` en `app_settings`. No es
  "último gana" del documento entero: cada carpeta y cada asignación
  (por hash del medio) lleva su fecha y se combina entrada por entrada
  (`MediaStore.MergeFolders`), así dos compus pueden cambiar cosas
  distintas, incluso sin conexión, sin pisarse. Solo se publica si el
  resultado difiere de la nube.
- Mover un medio: arrastrar la miniatura a la carpeta; lo que se sube con
  una carpeta abierta queda en esa carpeta. Borrar una carpeta no borra sus
  medios.
- Suite: dotnet 108/108, vitest 18/18, Playwright 31/31 y
  `git diff --check` limpio.
- Pendiente aparte: reporte de "tecla coma trabada" al abrir la app. El host
  no inyecta ni engancha teclas; un monitor de teclado de 15 min con la app
  abierta no registró ninguna coma (ni de hardware ni inyectada).
  Cerrado: el dueño confirmó que es de la compu que usan, no de la app.

## Feature: remoto independiente de la compu, letras y subida desde el celular (2026-11-17)

- Pedido del dueño. Con una presentación (HTML o pptx) del que predica y la
  compu proyectando otra cosa (versículo, letra), las flechas ‹ › del celular
  movían lo que puso la compu y la presentación quedaba "tildada". Ahora
  `step()` en `RemoteView`: fuera del aire, las flechas avanzan/retroceden SU
  presentación y la devuelven al aire (igual que tocar una miniatura).
- Remoto → CANCIONES: botón "+ Letra" abre el mismo `SongEditor`; la lista
  se refresca sola con `catalogSongsRev`.
- Remoto → SUBIR: sube videos/imágenes del celular a los medios de la compu
  con progreso (XHR).
- Bug de raíz encontrado al probarlo: los formularios cortaban a 128 MB
  (límite por defecto de ASP.NET) y un video grande fallaba con 500, también
  desde la compu. `FormOptions.MultipartBodyLengthLimit` sin tope.
- Suite: dotnet 109/109, vitest 18/18, Playwright 34/34 y
  `git diff --check` limpio.
- Visto y no tocado: en el remoto, "Siguiente" está pensado naranja y más
  ancho, pero Solid aplica el spread `...bigButton` después de las
  propiedades fijas y las pisa (ya pasaba antes de este cambio).

## Feature: zoom automático, atajos modificables y Biblia en tabla (2026-11-17)

- Pedido del dueño (netbook Conectar Igualdad 1366x768, Windows al 150 %:
  quedan 911x465 px de página y las columnas se pisaban; había que hacer
  Ctrl+- en cada arranque).
- **Zoom automático** (`lib/zoom.ts`): el operador necesita 1536x800 px; si
  la ventana tiene menos, `fitZoom` achica toda la interfaz con CSS `zoom`
  en `<html>` y se reajusta al cambiar el tamaño. Pantallas grandes, remoto
  y salidas quedan en 1. Las unidades vh/vw no siguen al zoom: el panel de
  medios y las ventanas del operador pasaron a %, y el borde arrastrable
  del panel divide las coordenadas del mouse por el zoom.
- **Atajos** (`lib/shortcuts.ts`, `ShortcutsPanel.tsx`, botón "Atajos"):
  cada acción acepta la tecla que se quiera (F2, letras, números,
  Ctrl/Alt+algo). Por defecto 1 = Canciones, 2 = Presentaciones,
  3 = Biblias; el resto sin atajo para no blanquear la pantalla por
  accidente. Locales a cada compu; flechas y espacio quedan fijos; no
  actúan al escribir en un cuadro de texto ni se repiten al mantener la
  tecla.
- **Biblia**: selector Cascada (listas de siempre, por defecto) / Tabla
  (libros en grilla de izquierda a derecha, separados en Antiguo y Nuevo
  Testamento con rótulos chicos; elegido el libro, grilla de capítulos).
  El modo se recuerda por compu.
- Aprendido: en Solid, `style={{ ...base, prop: x }}` aplica el spread
  después de las propiedades fijas y las pisa; armar el objeto fuera del
  JSX.
- Suite: dotnet 109/109, vitest 29/29, Playwright 42/42 y
  `git diff --check` limpio.

## Fix: los versículos largos se cortaban en la salida (2026-11-17)

- Pedido del dueño: que el texto bíblico entre siempre completo, en
  cualquier resolución.
- Causa raíz: `SlideView` ya achicaba la letra, pero medía contra el
  contenedor entero y no contra su espacio útil (sin el margen del 3 %).
  El texto podía meterse en el margen: centrado quedaba pegado al borde,
  y con posición Arriba/Abajo se cortaba (hasta 52 px a 1080p con
  Ester 8:9). Además no se re-ajustaba al cambiar el tamaño de la
  pantalla ni al terminar de cargar la tipografía.
- Fix: se mide contra el espacio útil; `ResizeObserver` + `loadingdone`
  de fuentes re-ajustan; la cita nunca queda más grande que el versículo;
  piso de 4 px (antes 12) para que nunca falte texto. Vale igual para
  canciones, previas del operador y miniaturas (mismo renderizador).
- Tests: Ester 8:9 en 3 posiciones × 4 resoluciones dentro del margen,
  re-ajuste al cambiar la resolución sin recargar, y que un versículo
  corto conserve el tamaño de Ajustes. Suite: dotnet 109/109, vitest
  29/29, Playwright 45/45 y `git diff --check` limpio.

## Feature: formato del texto, general y por partes (2026-11-17)

- Pedido del dueño: color, tamaño, negrita, cursiva y subrayado para la
  letra de canciones y de la Biblia, "como en Word". Eligió: estilo general
  + formato por partes dentro de cada canción.
- **Estilo general** (Ajustes → "Color y estilo de letra"): una fila para
  canciones y otra para versículos (color, N, K, S). Campos nuevos y
  opcionales en `DisplaySettings` (`Color/Bold/Italic/Underline` y
  `Verse*`); se sincronizan como el resto de la pantalla. Los colores se
  validan (#RRGGBB) en `ProjectionService.SetDisplay`, por donde pasan el
  operador, el remoto y la nube. La cita bíblica no hereda el estilo.
- **Por partes** (editor de canciones): barra N / K / S / colores / tamaño
  / "Quitar formato" que actúa sobre lo seleccionado (sin selección, la
  línea del cursor). La letra sigue siendo texto plano con marcas cortas
  (`[b]`, `[i]`, `[u]`, `[color=#RRGGBB]`, `[size=150]`), así la sync, los
  conflictos y la importación no cambian. `lib/richText.ts` las interpreta
  y `SlideView` las dibuja solo para canciones (`rich`): un versículo con
  corchetes no se toma como formato; `[B]`/`[Am]` (acordes) tampoco.
  Escenario y remoto muestran la letra limpia. La búsqueda ignora las
  marcas (`SongStore.StripMarkup`, misma gramática que el cliente).
- Simplificación deliberada: no es un editor WYSIWYG (contenteditable); las
  marcas se ven en el cuadro de texto y el resultado en la vista previa de
  al lado. Las compus con versión vieja muestran las marcas crudas hasta
  actualizarse.
- Hallazgo y fix de raíz: los E2E escribían el `config.json` REAL del
  operador (estilo de pantalla y `HevcSupported`); la app instalada lo
  tomaba como cambio local y lo sincronizaba a las otras compus. Ahora
  `RENUEVO_CONFIG` redirige el archivo y Playwright usa `e2e-config.json`.
- Suite: dotnet 112/112, vitest 41/41, Playwright 49/49 y
  `git diff --check` limpio.

## Fix: la app no se actualizaba al abrir en conexiones lentas (2026-11-17)

- Reporte del dueño: "cerré y abrí varias veces y no se actualizó".
- Causa raíz: el chequeo de arranque cortaba a los 6 s
  (`CheckForUpdatesAsync().WaitAsync(6 s)`) y la descarga a los 60 s. Contra
  GitHub el chequeo son 1 llamada a la API + 10 índices `releases.win.json`:
  medido con Velopack real, 3,4–3,9 s con buena conexión. En una compu o
  conexión más lenta pasa de 6 s, el `catch` lo traga y la app abre en la
  versión vieja, en cada arranque. Solo actualizaba el ciclo horario (app
  abierta más de 1 h y después cerrarla).
- Fix (`AppUpdater`): el chequeo de arranque ya no tiene límites propios y
  expone su fase. El splash espera hasta 15 s el chequeo y hasta 3 min la
  descarga, mostrando "Buscando actualizaciones…" / "Descargando la versión
  X…". Si se cansa, el operador entra y la actualización se aplica al cerrar
  (`WaitExitThenApplyUpdates`), nunca en medio de una sesión.
- Verificado de punta a punta con una instalación portable aislada
  (packId de prueba, 9.9.1 → 9.9.2 en 3 s, sin tocar la app real). El camino
  "splash cerrado → aplicar al cerrar" usa la misma llamada que el ciclo
  horario, que el log de Velopack muestra funcionando hoy (0.1.22 → 0.1.24).
- Ojo: las compus con versión anterior a 0.1.26 todavía tienen el
  actualizador viejo; para saltar la primera vez, dejar la app abierta 1 h y
  cerrarla, o correr el Setup.exe del último release.
- Suite: dotnet 116/116, vitest 41/41, Playwright 49/49 y
  `git diff --check` limpio.

## Fix: editor de letras fuera de pantalla y videos verticales recortados (2026-11-17)

- Reporte del dueño (netbook): la ventana del editor de letras aparecía
  corrida hacia abajo, sin Guardar/Cancelar a la vista.
- Causa raíz (regresión de 0.1.23, al pasar las ventanas de vh/vw a %): el
  fondo del editor era un grid con `place-items: center`; el alto en % de la
  ventana se resolvía contra una fila automática que crece con el contenido.
  Con una canción de muchas diapositivas la vista previa hace la fila más
  alta que la pantalla y la ventana queda centrada en esa fila, o sea, abajo
  y cortada (en cualquier pantalla, también Full HD). Mis pruebas usaban
  canciones de 2 diapositivas y por eso no lo vi.
- Fix: el fondo del editor centra con flex (el % se mide contra la pantalla)
  y la ventana usa `box-sizing: border-box`. Test: canción de 24 diapositivas
  en 6 tamaños de ventana, ventana y botones dentro de la pantalla. Ajustes y
  Atajos no tenían el problema (son contenedores con scroll) y quedaron con
  su test.
- Videos verticales (tipo TikTok): como fondo se recortaban (`cover`) y se
  perdía casi todo. Ahora un fondo más alto que ancho se muestra entero
  (`contain`, negro a los costados), en la salida y en la vista previa del
  operador; lo horizontal sigue llenando la pantalla. Vale también para
  imágenes verticales.
- Suite: dotnet 116/116, vitest 42/42, Playwright 56/56 y
  `git diff --check` limpio.

## Fix urgente: letra diminuta / tamaño de la diapositiva anterior (2026-11-17)

Dos regresiones mías en el ajuste automático de letra (`SlideView`),
encontradas al revisar una captura y no por los tests, que solo miraban
"entra en el margen" y no "se lee":

- **0.1.24 → 0.1.27, letra diminuta en Full HD**: al medir contra el
  espacio útil (sin el margen del 3 %) quedó un ancho con decimales
  (1804,8 px a 1920) comparado contra `scrollWidth`, que viene redondeado
  (1805). Un texto de varias líneas ocupa todo el ancho y "no entraba"
  nunca: la letra se achicaba hasta caber en UNA línea (Juan 3:16 a 26 px,
  Ester 8:9 a 9 px en 1920x1080; igual en 1024x768). En 1366/1280 el
  redondeo caía del otro lado y no se notaba. Fix: `Math.ceil` del espacio
  útil.
- **0.1.25 → 0.1.27, tamaño de la diapositiva anterior**: al meter el texto
  en `<Show>/<For>` (formato por partes), el efecto de ajuste pasó a correr
  antes de que Solid pusiera el texto nuevo en el DOM y medía la diapositiva
  ANTERIOR (una corta después de una larga quedaba chica; una larga después
  de una corta podía cortarse). Fix: el ajuste corre en una microtarea.
- Tests nuevos que sí miran legibilidad: tamaño mínimo y cantidad de líneas
  en 5 resoluciones (Juan 3:16, Ester 8:9, estrofa larga) y tamaño propio de
  cada diapositiva al navegar y al cambiar de versículo a canción.

## Feature: edición en vivo y menú de navegación de la Biblia (2026-11-17)

- **Edición en vivo** (pedido del dueño; cambia la regla del snapshot, ver
  `CLAUDE.md` y `docs/decisions.md`): al guardar cambios en la canción que
  está en vivo, el operador re-proyecta solo con la letra nueva
  (`projection/live` con `refresh: true`, que conserva "Limpiar"). Se fue el
  cartel "versión más nueva" y su botón. `matchIndex`: si se corrigió el
  slide actual sin cambiar la cantidad de slides, se queda en el mismo.
- **Biblia → Menú**: tercer modo junto a Cascada y Tabla. Libros siempre a
  la vista a la izquierda (por testamento); el libro elegido despliega sus
  capítulos. Se recuerda por compu.
- Suite: dotnet 117/117, vitest 44/44, Playwright 59/59 y
  `git diff --check` limpio.

## Feature: paneles ajustables, fondos desde el celular y relleno de videos verticales (2026-11-17)

- **Remoto**: la lista de canciones se estira, achica u oculta con una línea
  naranja debajo (arrastrar; un toque la oculta/muestra). Llevada hasta abajo
  oculta las diapositivas. La pestaña SUBIR pasó a FONDOS: además de subir,
  lista los videos e imágenes listos y un toque los pone o saca de fondo.
- **Operador**: se arrastran el ancho de la columna izquierda, el de la
  derecha (pantallas) y el borde entre SERVICIO y CANCIONES (`lib/drag.ts`,
  con zoom). Se recuerda por compu.
- **Biblia**: la tabla de libros es una ventana encima (no empuja los
  versículos). El tamaño de los cuadros es propio de cascada, tabla y menú.
- **Atajos**: el del fondo ahora lo saca y lo vuelve a poner
  (`POST /api/projection/background/toggle`; el host recuerda el último
  fondo, se haya quitado a mano o por una presentación). Al restablecer la
  salida (EN VIVO) la ventana de salida se quedaba con el teclado y los
  atajos dejaban de responder: el host devuelve el foco al operador. Esto
  último está corregido leyendo el código; no se pudo probar con un segundo
  monitor real.
- **Ajustes**: ventana ancha en dos columnas; entra sin desplazarse en
  1366x698 (netbook sin barra de tareas).
- **Fondo vertical**: los costados se llenan con el mismo fondo agrandado,
  borroso y al 50 % (lienzo de 160 px pintado por cuadro: un solo video
  decodificado). El operador lo ve igual en su vista previa.
- Suite: dotnet 120/120, vitest 44/44, Playwright 70/70 y
  `git diff --check` limpio.

## Feature: lista de diapositivas, servicio flotante y escenario minimizable (2026-11-17)

- **Diapositivas**: la columna izquierda tiene un botón Canciones /
  Diapositivas. La segunda lista todo lo guardado en la compu, esté o no en
  el servicio: PowerPoint y HTML en grupos separados, lo más nuevo primero,
  con "+" para sumarlo al servicio (`GET /api/pptx`, `GET /api/decks`). El
  nombre de un pptx se guarda en `title.txt` junto a sus imágenes; los
  subidos antes lo toman del servicio la primera vez que se listan y, si ya
  no estaban ahí, figuran como "Presentación abc123" (se reconocen por la
  miniatura de su primera diapositiva).
- **Servicio**: dejó la columna y es una ventana flotante no modal
  (`ServiceWindow.tsx`), que se abre con el botón "Servicio · N" de la barra
  superior, se mueve desde su título y se estira desde su esquina. Abierta o
  cerrada, posición y tamaño se recuerdan por compu. Arranca cerrada.
- **Escenario**: su vista previa se minimiza / muestra con un botón.
- **Splash**: "Buscando actualizaciones…" ya no aparece en cada arranque;
  solo si el chequeo tarda más de 6 s. "Descargando la versión X…" aparece
  cuando de verdad hay una versión nueva.
- Suite: dotnet 122/122, vitest 44/44, Playwright 73/73 y
  `git diff --check` limpio.

## Fix: la letra "saltaba" al editar en vivo y la pantalla se trababa con Limpiar (2026-11-17)

Reporte del dueño tras las versiones 0.1.24–0.1.29.

- **Se trababa al tocar Limpiar / pasar de diapositiva** (regresión de 0.1.24,
  ajuste automático de la letra): el efecto de ajuste de `SlideView` dependía
  de `display`, que en la grilla del operador se arma a partir del estado de
  proyección; cada acción volvía a medir TODAS las miniaturas. Medido con una
  canción de 40 diapositivas y CPU 6x más lenta: ~300 mediciones y ~1 s por
  clic. Fix: las dependencias del ajuste pasan por un memo (`fitKey`) y el
  texto por partes también; ahora 14–30 mediciones (solo las vistas previas).
  Test: `e2e/perf.spec.ts`.
- **Saltaba a cualquier letra al editar en vivo** (0.1.28): (1) con un
  estribillo repetido, `matchIndex` buscaba el texto desde el principio y
  mandaba la proyección a la primera aparición; (2) el operador calculaba la
  diapositiva con el estado de cuando empezó a guardar: si mientras tanto se
  pasaba de diapositiva o se proyectaba otra cosa, el refresco lo pisaba;
  (3) cada edición disparaba dos refrescos. Fix: con `refresh: true` el host
  decide la diapositiva bajo su lock con lo que hay en pantalla en ese
  instante (`ProjectionService.MatchIndex`, N-ésima aparición → N-ésima
  aparición), ignora el refresco si ya hay otra cosa en vivo, y el operador
  refresca una sola vez. `matchIndex` de TS se eliminó (tests portados a C#).
- **Columna izquierda**: el buscador y sus botones bajan de renglón si la
  columna es angosta; si queda muy baja (panel de medios subido), la columna
  se desplaza entera y las listas conservan 132 px. El estado de
  sincronización pasó a la barra superior, compacto (detalle en el tooltip).
- Suite: dotnet 133/133, vitest 39/39, Playwright 75/75 y
  `git diff --check` limpio.

## Feature: borrar diapositivas y botón Servicio en la columna (2026-11-17)

- **Borrar presentaciones**: cada PowerPoint o HTML de la lista Diapositivas
  tiene una ✕ (dos clics, como los medios). `DELETE /api/pptx/{hash}` y
  `DELETE /api/decks/{id}`: solo ids hex, 409 si está al aire (o si
  PowerPoint todavía tiene el archivo abierto), y quita sus ítems del
  servicio para no dejar entradas rotas. Solo borra en esta compu (las
  presentaciones no se sincronizan).
- **Botón Servicio**: pasó de la barra superior a la columna izquierda,
  arriba de Canciones / Diapositivas.
- Suite: dotnet 139/139, vitest 39/39, Playwright 77/77 y
  `git diff --check` limpio.

## Fix/feature: Limpiar con presentaciones, fondo que no se quita y vista previa animada (2026-11-17)

- **Limpiar no sacaba el PowerPoint ni el HTML** (había que proyectar una
  letra y recién limpiar): el slideshow real de PowerPoint y la imagen de la
  diapositiva ignoraban `Clear`. Ahora Limpiar cierra el slideshow y oculta
  la diapositiva / el deck en la salida y en la vista previa; Limpiar de
  nuevo los vuelve a mostrar donde estaban.
- **El fondo ya no se quita al proyectar una presentación** (decisión del
  dueño, reemplaza la regla anterior): la presentación lo tapa y, mientras
  lo tapa, el fondo ni se dibuja (el video no se decodifica). Al Limpiar se
  ve el fondo que estaba.
- **Vista previa animada**: el host arma una copia chica de cada video
  (`{hash}.preview.mp4`: 180p, 15 fps, sin audio, siempre H.264) al
  optimizarlo, o la primera vez que se usa de fondo si es anterior. La vista
  previa "Salida pública" la reproduce y sigue la posición que informa la
  salida real. Se apaga por compu en Ajustes. No se sincroniza: cada compu
  arma la suya.
- La parte de PowerPoint real (cerrar el slideshow con Limpiar) está
  corregida leyendo el código; los tests cubren la salida web, no la ventana
  de PowerPoint sobre un segundo monitor.
- Suite: dotnet 141/141, vitest 39/39, Playwright 79/79 y
  `git diff --check` limpio.

## Fix: escribir en el editor con la canción en vivo y teclado "muerto" (2026-11-17)

Reporte del dueño: "cuando quiero editar la letra en vivo se tilda y no me
deja usar el teclado, tampoco con Limpiar activo". En el navegador de pruebas
escribir funciona igual en vivo, con Limpiar y sin proyectar; lo que sí se
midió y se corrigió:

- **Editor**: cada tecla rearmaba la vista previa y volvía a medir la letra
  (12 mediciones por tecla; ~90 ms por tecla con CPU 6x más lenta, o sea
  más lento que el tipeo en una compu chica que además decodifica el video
  de fondo). Ahora la vista previa se actualiza 250 ms después de dejar de
  escribir; lo escrito y lo guardado no esperan. Test en `e2e/perf.spec.ts`.
- **Teclado después de un control deslizante**: tras mover "Tamaño" o la
  barra del video, el foco quedaba en ese control y ni las flechas ni los
  atajos respondían hasta hacer clic en otro lado. Ahora solo los cuadros de
  texto se quedan con las teclas. Test en `e2e/shortcuts.spec.ts`.
- No se pudo reproducir un bloqueo total del teclado; si persiste en la app
  instalada hay que mirar el foco entre ventanas (WebView2 / salida).
- Suite: dotnet 141/141, vitest 39/39, Playwright 81/81 y
  `git diff --check` limpio.

## Cambio: la versión de la Biblia ya no se re-proyecta sola (2026-11-17)

- Pedido del dueño: en plena reunión, cambiar de versión para mirarla salía
  directo en la pantalla. Ahora `switchVersion` solo cambia lo que ve el
  operador; lo proyectado sigue en la versión que estaba hasta que se elige
  un versículo. (Reemplaza el comportamiento anterior de re-proyectar el
  capítulo en vivo en la versión nueva.)
- Suite: dotnet 141/141, vitest 39/39, Playwright 81/81 y
  `git diff --check` limpio.

## Fix: el teclado del operador se perdía con cada cambio de proyección y el editor no lo tomaba (2026-11-17)

Reporte del dueño (segunda vez): en vivo y con Limpiar, al querer editar la
letra "no deja usar el teclado, funciona como si cambiara de diapositiva".
Reproducido con las ventanas reales del host (`WebWindow` + WebView2, un
operador y una salida, clics y teclas de verdad). Eran dos causas:

- **La salida se quedaba con el teclado** (host, desde agosto): con cada
  cambio de proyección —Limpiar, pasar de diapositiva, guardar la canción en
  vivo— `Program.cs` hacía `TopMost = …` sobre las salidas, y en WinForms eso
  ACTIVA la ventana aunque el valor no cambie. El operador dejaba de recibir
  teclas hasta volver a hacer clic en su ventana. Ahora `WebWindow.PlaceOutput`
  la deja por encima con `SetWindowPos(…, SWP_NOACTIVATE)`. Medido antes /
  después: una tecla tras el cambio se perdía / ahora llega a la letra. Test:
  `tests/host/Windows/WebWindowTests.cs`. (Al restablecer las salidas la
  ventana que reaparece sí se activa; sigue el arreglo anterior que le
  devuelve el foco al operador.)
- **El editor no tomaba el teclado** (UI): se abría sin el cursor en la letra
  y los atajos seguían activos por detrás; escribir sin hacer clic antes
  pasaba de diapositiva (espacio, flechas) o cambiaba de pestaña (1, 2, 3).
  Ahora, con el editor abierto, las teclas no son atajos, y se abre con el
  cursor en la letra (en el título si es canción nueva; en el celular no, para
  no tapar la letra con el teclado). Test en `e2e/shortcuts.spec.ts`.
- Suite: dotnet 142/142, vitest 39/39, Playwright 82/82 y
  `git diff --check` limpio.

## Feature: bordeado de color, transiciones, Loop / Silenciar, borrar canciones y número de versículo (2026-11-18)

Pedido del dueño, todo junto.

- **Biblias**: cada cuadro lleva solo el número del versículo, abajo (antes
  "Juan 3:16" arriba).
- **Salida pública (columna derecha)**: se fueron Arriba / Medio / Abajo y
  "Caja negra". En su lugar, tres botones que abren sus opciones debajo:
  **Bordeado** (prender / apagar la caja y elegir su color: paleta + color
  libre), **Transición letras** (Ninguna, Fundido, Deslizar, Zoom,
  Desenfoque; canciones y versículos) y **Transición medios** (Ninguna,
  Fundido, Deslizar, Zoom; fondos de video / imagen y PowerPoint). Lo nuevo
  viaja en `DisplaySettings` (`boxColor`, `textTransition`,
  `mediaTransition`): se guarda, se sincroniza y el host solo acepta colores
  #RRGGBB y transiciones conocidas. La posición pasó a Ajustes.
- **Transiciones** (`Swap.tsx`): en la salida, fondo, diapositiva y letra van
  cada uno en una capa; con transición elegida la capa anterior sale
  mientras la nueva entra (CSS). En "Ninguna" (por defecto) no cambia nada
  respecto de antes: una sola capa que se actualiza en el lugar.
- **PowerPoint**: el slideshow real lo dibuja PowerPoint, así que la
  transición elegida se le pone a cada diapositiva por COM al abrir la
  presentación (solo en memoria; reemplaza las del archivo). Probado que
  PowerPoint la acepta (`PowerPointControllerTests`); NO se pudo comprobar a
  ojo que se vea al pasar de diapositiva en el segundo monitor.
- **Video de fondo**: el cartel "Video en loop" son ahora dos botones, **Loop**
  y **Silenciar** (`videoLoop`, `videoMuted` en `DisplaySettings`). Sin loop
  el video se queda en el último cuadro; al volver a prenderlo arranca.
- **Canciones**: ✕ en cada canción de la lista (dos clics, como las
  presentaciones). Es el mismo borrado que "Eliminar" del editor.
- **Bug encontrado por los tests** (host, ya existía): con dos cambios de
  proyección a la vez, los avisos salían fuera del candado y podían llegar
  al revés; las pantallas quedaban con el estado viejo hasta el próximo
  cambio. Ahora `ProjectionService` avisa dentro del candado.
- Suite: dotnet 145/145, vitest 39/39, Playwright 89/89 (dos corridas
  seguidas) y `git diff --check` limpio.

## Feature: remoto en notebook con modo predicación y apuntes con formato (2026-11-22)

Diseño aprobado por el dueño en el lienzo "Renuevo Presenter" (artboards de
notebook).

- **Remoto responsivo** (`RemoteView`): desde 760 px de ancho (notebook,
  tablet acostada) el servicio, las canciones, los fondos y el buscador de
  pasajes pasan a una columna lateral, la grilla suma 2 columnas y los
  botones del pie llevan nombre. Por debajo, la vista de celular de siempre.
  Misma URL `/remote`.
- **Modo predicación en notebook** (`ModeratorView` con `wide`): columna
  angosta con la diapositiva EN PANTALLA (borde y halo naranja) y debajo las
  PRÓXIMAS en grilla de 2 columnas, tantas filas enteras como entren
  (`upcomingCount`, con test) y nunca más de las que quedan; clic = saltar.
  El apunte ocupa el resto del ancho y su letra baja (40 → 12 px) hasta que
  entra sin scroll. Pie con "6 de 16 · faltan 10" y una barra por
  diapositiva (`DeckProgress`, clic = saltar).
- **Teclado / control de presentaciones** en el remoto: flechas, Re Pág /
  Av Pág y espacio avanzan o retroceden (no mientras se escribe en un campo
  ni con el editor de letras abierto).
- **Apuntes con formato**: al subir el deck se guarda el HTML de
  `aside.notes` saneado (`sanitizeNotes`): negrita, cursiva, subrayado,
  resaltado (`<mark>`), colores en línea / `<font color>`, títulos, listas y
  citas. Scripts, imágenes, enlaces, atributos y estilos con `url()` se
  descartan; se re-sanea también al mostrar. Los colores puestos por clases
  del CSS del deck no se conservan (solo los escritos en línea). Decks viejos
  con texto plano se siguen viendo igual. El escenario muestra el apunte en
  texto plano (`stagePlain`, compartido por la salida y la vista previa).
- **Host**: volver a subir la misma carpeta reescribe `deck.json` (antes, con
  el mismo hash, se quedaban los apuntes viejos): así un deck ya cargado toma
  el formato al subirlo de nuevo. Test `Upload_SameContentAgain_RefreshesTheNotes`
  (RED → GREEN).
- **Bug encontrado al revisar capturas** (ya existía): con
  `style={{ ...base, clave }}` el compilador de Solid fija la clave en el
  template y el spread la pisa. Por eso "Siguiente" del remoto nunca fue
  naranja ni más ancho, y en el operador los botones Atajos / Ajustes y
  "Editar" perdían su color o tamaño. Ahora se mezclan con una función
  (`button(...)`, `buttonWith(...)`); test E2E del naranja.
- Suite: dotnet 146/146, vitest 40/40, Playwright 91/91 y `git diff --check`
  limpio.

## Feature: cajas de color en los apuntes del deck (2026-11-26) — v0.1.40

Para que el apunte del modo predicación se vea como el bosquejo HTML
(versículo en caja roja, aplicación en verde, pregunta/puente en dorado).

- **`noteStyle(css, block)`** (`src/ui/src/lib/deck.ts`): filtro de estilos en
  línea, usado por `sanitizeNotes`. Solo valores literales (sin `url()`,
  `var()`, `calc()`, `expression`, `%`, negativos). Contrato:
  - Todo elemento conservado: `color`, `background-color`, `font-weight`
    (`bold` / 600-900 → 800), `font-style: italic`.
  - Solo en línea (SPAN, STRONG, EM, U, MARK…): `text-decoration: underline`.
  - Solo en bloques (DIV, P, BLOCKQUOTE, LI, H1-H6, UL, OL): `background`
    con un único color (pasa a `background-color`), `border-left: Npx solid
    <color>` (N ≤ 12), `padding` (1-4 valores, ≤ 40px / 2.5em),
    `border-radius` (≤ 16px / 1em), `margin-top` / `margin-bottom`
    (≤ 32px / 2em).
  - Todo lo demás (`position`, `display`, `width`, `font-size`, …) se
    descarta. Tests de vitest RED → GREEN para cada estilo aceptado y para
    los valores peligrosos o fuera de rango.
- **CSS del moderador**: la negrita sigue en blanco, salvo dentro de algo
  con `color` en línea (una caja), donde toma ese color. El ajuste de letra
  (`fitFontSize`) mide el DOM real, así que las cajas (padding en `em`)
  entran en el cálculo: verificado en el E2E que el apunte con caja entra sin
  scroll.
- **E2E** (`deck.spec.ts`): un apunte con caja (fondo, borde izquierdo,
  padding, esquinas, más `position`/`width`/`url()` que deben caer) se ve con
  esos estilos en el celular (390 px) y en la notebook (1366 px); `<u>` y
  `text-decoration: underline` subrayan.
- El escenario sigue mostrando el apunte en texto plano.
- Suite: dotnet 146/146, vitest 47/47, Playwright 92/92 y `git diff --check`
  limpio.

## 2026-12-17 — Videos «Optimizando… 0%» eternos y Supabase pausado (0.1.41)

- **Videos colgados**: si la app se cerraba a mitad de FFmpeg (actualización,
  apagado), la fila quedaba `processing` para siempre: la cola solo toma
  `pending` y el borrado lo rechaza («media in use»). Había dos así desde el
  17/10 y el 17/11. `IngestQueue.Start` ahora re-encola los `processing`
  (`MediaStore.RequeueProcessing`); es seguro porque hay instancia única
  (mutex). Test RED → GREEN.
- **Sync muerta en silencio**: el proyecto Supabase Free estaba pausado otra
  vez (el host no resuelve en DNS) y la barra solo decía «Sin conexión». Ahora
  `ISyncTransport.IsServerMissingAsync` distingue «hay red pero el proyecto no
  existe en DNS» y la barra muestra «Supabase pausado» en rojo, con el paso
  para restaurarlo en el tooltip. Los cambios locales siguen pendientes y
  suben solos al volver.
- **Prevención**: `.github/workflows/supabase-keepalive.yml` consulta la base
  cada 2 días (secrets `SUPABASE_URL`, `SUPABASE_ANON_KEY`, `CHURCH_CODE`).
  Pendiente: push + cargar los secrets (requiere aprobación del dueño).
- Suite: dotnet 148/148, vitest 47/47, build UI y `git diff --check` limpios.

## 2026-12-17 — «Sin conexión» por subida de video cortada (0.1.42)

- Con Supabase restaurado, la barra volvía a «Sin conexión · 1»: lo pendiente
  era un video de 46 MB cuya subida tarda ~91 s, y el `HttpClient` cortaba
  todo a los 20 s. Cada ciclo fallaba ahí y salteaba el resto (bajar medios,
  biblias, ajustes). Ahora subidas y bajadas de Storage usan un cliente aparte
  con 30 min (y la subida va en streaming, sin cargar el archivo en memoria);
  la API sigue en 20 s. Test con servidor local lento, RED → GREEN.
- Keepalive de GitHub Actions: cargado con sus secrets, pero GitHub no corre
  jobs porque la cuenta está bloqueada por facturación.
- Suite: dotnet 149/149, vitest 47/47, build UI y `git diff --check` limpios.
- **Keepalive movido a Vercel** (GitHub Actions no corre: cuenta bloqueada por
  facturación). Proyecto `renuevo-supabase-keepalive` (team pmpelocs-projects,
  Hobby, gratis): `api/keepalive.js` consulta `songs` con la anon key y un cron
  diario a las 12:00 UTC lo dispara. Probado: «supabase 200». Se borraron el
  workflow y los secrets de GitHub.

## 2026-12-17 — Netbook fluida, cierre rápido, fondo sobre PowerPoint y reordenamiento (0.1.43)

Pedido del dueño: tiene que andar bien en una netbook de gobierno (Conectar
Igualdad / Juana Manso).

- **La app se trababa por la cola de videos**: en cada arranque sin HEVC (las
  netbooks) se volvían a encolar *todos* los videos para revisar su códec:
  quedaban «Optimizando…» sin poder usarse y el panel de medios se recargaba
  tres veces por video. Se quitó (`RequeueReadyVideos`): los que bajan de la
  nube ya entran a la cola una vez (`ApplyRemote`). FFmpeg ahora corre en
  prioridad `Idle`, con la mitad de los núcleos (mínimo 1) y preset
  `veryfast` (misma CRF 22): termina antes y deja aire a la proyección. Test
  `VideoEncoder_LeavesHalfTheCoresFree_AndUsesAFastPreset`.
- **Cerrar y volver a abrir**: el servidor esperaba 30 s (medido en el test)
  a que las salidas y los celulares cerraran sus sockets; ahora corta a los
  2 s. Al cerrar se cierran las salidas, la cola y cualquier FFmpeg en curso
  (`Ffmpeg.KillAll`; lo que quedó a medias se retoma al abrir). Si se abre
  mientras la anterior se está cerrando, espera y abre (antes no hacía nada).
  Tests `Dispose_WithAnOpenWebSocket_FinishesQuickly` (30 s → 2 s, RED →
  GREEN) y `KillAll_StopsARunningFfmpeg…`.
- **PowerPoint → video / Biblia**: la salida ya no borra el video cuando una
  presentación lo tapa; queda oculto y en pausa y al volver sigue sin
  recargar.
- **Tocar un fondo con una presentación en vivo la saca** (como Limpiar) y
  muestra el fondo; antes había que poner una letra o un versículo. Con la
  presentación encima, tocar el fondo en uso lo muestra en vez de quitarlo.
- **Operador**: Ajustes a la izquierda, «Renuevo Presenter» al medio; Atajos
  pasó a Ajustes (sub-ventana); la hora pasó a una columna a la derecha del
  panel de medios. Carpetas y hora se estiran arrastrando su borde y se
  contraen con su flecha (se recuerda por compu). Bordeado, Transición letras
  y Transición medios quedan en un solo botón «Bordeado y transiciones».
- **Ajustes**: Código de iglesia, Sincronización y Pantallas (toda la columna
  derecha) se contraen; código y sync arrancan contraídos y entonces el QR se
  agranda (220 px). La versión va abajo a la izquierda, con otro color cada
  vez que se abre.
- Suite: dotnet 156/156, vitest 47/47, Playwright 95/95 y `git diff --check`
  limpio.

## Ícono nuevo de la familia Renuevo (2026-12-19)

- Presenter adopta el sello de la familia Renuevo (dirección E «Síntesis»,
  lienzo https://claude.ai/artifact/WGpQUkx3qVSuHaESXZBNG4): cuadrado con la
  esquina superior derecha en punta, naranja `#FF6A2B`, con tres líneas de
  letra blancas. Reemplaza la «R» negra sobre naranja.
- Fuente: `src/ui/public/brand/presenter-mark.svg` y `presenter-maskable.svg`.
  De ahí salen `src/host/app.ico` (16–256 px, sello con fondo transparente,
  trazo más grueso en 20 y 32 px), el favicon, `icon-192/512` y
  `apple-touch-icon` (naranja a sangre, como Music) y `maskable-512`. Los PNG
  se generaron con sharp (prestado de renuevo-music, sin dependencia nueva).
- Splash: dibuja el sello con GDI+ (`PresenterMark`); test
  `PresenterMarkTests` (esquina en punta y escala). Manifest: `short_name`
  «Presenter» e ícono maskable.
- Suite: dotnet 158/158, vitest 47/47 y `git diff --check` limpio.

## Editor de canciones, Diapositivas, barra de medios y videos borrados que volvían (2026-12-19)

- **Editor de canciones**: el título ocupa la mitad de la fila y es un poco más
  bajo (48 → 42 px). Negrita, cursiva, subrayado, colores, tamaño y «Quitar
  formato» pasaron a un botón «Formato ▾» arriba a la derecha que se
  despliega hacia abajo (se cierra tocando afuera o con Esc). El cuadro de la
  letra arranca más angosto (460 px) y su ancho se cambia arrastrando una
  manija naranja que aparece solo con «↔ Ancho de la letra» (abajo a la
  izquierda) prendido; se recuerda por compu.
- **Vista previa del editor con el fondo en uso**: cada cuadro muestra el
  fondo que está al aire. De un video se usa su miniatura fija (una sola
  imagen para todos los cuadros); un video en movimiento por cuadro gastaría
  mucho en la netbook.
- **Diapositivas**: «+ PowerPoint» y «+ HTML (carpeta)» son naranjas con
  letras negras, como EN VIVO. Los grupos POWERPOINT y HTML se contraen y
  expanden con su flecha (muestran la cantidad) y se recuerda.
- **Barra de medios**: Tamaño quedó al lado de Imágenes (separado), + Agregar
  donde estaba Tamaño. El texto «o arrastrá archivos acá» pasó abajo, con los
  medios; al arrastrar archivos los medios se ocultan y «Soltá los archivos
  acá» queda en el medio.
- **Videos borrados que volvían a aparecer** (causa raíz): al eliminar se
  borraban los archivos uno por uno y recién al final se marcaba como
  eliminado. Si un archivo seguía abierto (el fondo recién usado, que la
  salida o la vista previa todavía leían) el borrado se cortaba a la mitad:
  el video quedaba vivo, a veces sin miniatura. Ahora primero queda la
  lápida (no vuelve nunca, ni por la sync) y después se borra lo que se
  pueda; lo trabado se limpia al abrir la app (`MediaFiles.SweepRemoved`) o
  cuando termina la conversión. Lo que está «Optimizando» también se puede
  eliminar (FFmpeg termina en prioridad baja y su salida se descarta). Tests
  `Delete_WithAFileStillOpen_HidesTheMediaForGood`,
  `Delete_WhileOptimizing_HidesTheMedia`,
  `SweepRemoved_DeletesOnlyTheFilesOfRemovedMedia` y
  `MediaDeletedWhileConverting_ItsFilesAreCleanedAndItStaysHidden` (RED → GREEN).
- Suite: dotnet 162/162, vitest 47/47, Playwright 100/100 y `git diff --check`
  limpio.
- NDI quedó descartado por ahora (pesado para la netbook); se eligió la
  página para OBS (ver abajo).

## Salida para OBS (2026-12-19)

- Decidido por el dueño: en vez de NDI, una página para la fuente
  «Navegador» de OBS. `/output/obs` es la salida pública tal cual (fondo,
  letra, versículos, PowerPoint como imágenes, decks HTML);
  `/output/obs?fondo=no` deja solo letras y diapositivas sobre transparente
  (pantalla negra no deja un rectángulo negro). Sin internet: todo sale de
  esta compu por la red local.
- Llega por el mismo WebSocket que el proyector, al mismo tiempo (test de
  latencia API→OBS < 250 ms, igual que la salida pública; en la compu real
  son milisegundos). El video va sin sonido, no informa su posición y sigue
  la del proyector (salta si se desfasa más de 0,5 s).
- Otras compus de la red (varias a la vez): `?codigo=` en la dirección entra
  sola (AccessGate), y la cookie queda 5 años. Ajustes → «Transmisión (OBS)»
  da las direcciones para copiar; las de otra compu van con el nombre de esta
  (`hostUrl` en /api/system/info), así no se rompen si el router cambia la
  IP. La página se recarga sola cuando cambia la versión de la app.
- Suite: dotnet 163/163, vitest 47/47, Playwright 108/108 y `git diff --check`
  limpio.

## Entrega 1 de los pedidos del 2026-12-20: video, Esc, OBS y HDMI (2026-12-20)

- **Loop sin corte negro**: el fundido a negro de los últimos 0,4 s se quitó. Con
  Loop prendido el video vuelve a 0 un segundo antes del final, decidido por
  cuadro (`requestVideoFrameCallback`, `lib/loop.ts`); en el proyector, OBS y la
  vista previa del operador. Videos de 2 s o menos quedan con el loop nativo.
  OBS mide el desfase en el ciclo (`videoDrift`) para no saltar en el empalme.
- **Pausa y velocidad** al lado de Loop y Silenciar: «Pausa»/«Reproducir» y
  «1×» → «0,75×» → «0,5×». `VideoPaused` y `VideoRate` en DisplaySettings
  (el host solo acepta 0.5, 0.75 y 1). Un fondo nuevo arranca reproduciendo.
- **OBS sin fondo no muestra PowerPoint ni HTML** (`/output/obs?fondo=no`); con
  fondo, igual que antes.
- **Esc cierra la ventana de arriba** (Ajustes, editor de letras, Servicio,
  Importar, Conflictos; con Atajos encima, primero Atajos). `lib/escape.ts`:
  pila con un solo listener en burbuja; lo que ya usaba Esc por dentro (menú
  Formato, captura de atajos) manda. El editor con cambios sin guardar no se
  cierra con Esc (Cancelar descarta sin preguntar; Esc no tira trabajo).
- **HDMI en caliente** (`Windows/OutputWindows.cs`, decisión pura en
  `Displays/OutputLayout.cs`): se escucha `SystemEvents.DisplaySettingsChanged`
  con 1 s de espera para agrupar. Al aparecer el monitor la salida abre en
  pantalla completa; si se desconecta, pasa a una ventana chica normal (480x270,
  con borde, en la barra de tareas, sin TopMost) que se puede cerrar sin cerrar
  la app. Entre modos se cambia de ventana en vez de transformarla (cambiar
  ShowInTaskbar recrea el handle y puede dejar el WebView2 en negro). El título
  del operador se actualiza solo; PowerPoint usa el monitor público actual y sin
  monitor no abre el slideshow encima del operador. Pendiente probar con
  proyector real.
- **Tirones**: medido con Playwright, CPU frenada 4x y 6x, video 1080p de fondo,
  operador abierto y 60 cambios de diapositiva: 0 cuadros perdidos y una sola
  tarea larga (~200 ms) al cargar la página, que no se repite. No se reproduce
  fuera de la compu real; sospechas: doble decodificación (vista previa animada
  del operador + proyector) o GPU. Pendiente medir en la compu donde pasa.
- `WebWindowTests.PlaceOutput_NeverTakesTheKeyboardFromTheOperator` falla
  también en el commit anterior (foco de Windows en esta sesión): no es de estos
  cambios.
- Suite: dotnet 173/174 (el de foco de arriba), vitest 58/58, Playwright
  111/111 y `git diff --check` limpio.
- Siguen después de esta: Entrega 2 (Opciones de medios: orden, alcance,
  etiquetas, Aplicar cambios; clic derecho → mover a carpeta) y Entrega 3
  (fondo predeterminado de canciones con vista previa; fondo fijo de la Biblia).
- Publicada como **v0.1.47** (release.ps1 + GitHub con gh, verificado como latest).
  Lo que falta de estos pedidos y las decisiones tomadas: `docs/pendientes-2026-12-20.md`.

## Presentaciones desde elrenuevo.ar (2026-12-22, publicado en v0.1.48)

- `src/host/Deliveries/`: cliente, tabla local `deliveries`, ciclo cada 60 s,
  descompresión segura, reemplazo y recibos. `PptxLibrary` junta la importación
  de PPTX que estaba en `AppServer`. UI: `DeliveryNotices.tsx` y `lib/deliveries.ts`.
- Variables para pruebas: `RENUEVO_SITE_URL` y `RENUEVO_DELIVERIES`.
- Probado contra un sitio de mentira que cumple el contrato, y con archivos reales
  (el .zip de Navidad, 14 placas, y un PPTX de 3).
- **Falta**: la parte web (tarea 006, la hace Duet), cargar `PRESENTER_CODE` en
  Vercel, la prueba completa con el dueño y recién ahí publicar la versión.
- Verificación: dotnet 197/197, vitest 62/62, Playwright 113 (108 en la corrida completa; 5
  de cola de videos y tamaño de letra fallaron con la compu al 100 % y pasaron solas).

### Prueba real con elrenuevo.ar (2026-12-23)

- Con el sitio y Supabase de verdad, en esta compu y con una biblioteca aparte: .zip recibido (14 placas), proyectado,
  corregido con la vieja al aire (no la tocó), .pptx agregado aparte (3 placas) y las dos quitadas desde el panel.
- Arreglado: el aviso «Hay una versión nueva…» quedaba en pantalla después de pasar a la nueva y tapaba a los
  siguientes. Ahora se va solo cuando la vieja sale del aire.
- Publicada como **v0.1.48** (release.ps1 + GitHub con gh, huellas comparadas, verificada como latest).
- Falta: probar en la compu del templo.

## Lista de canciones desde Renuevo Music (2026-12-25, publicado en v0.1.49)

- `src/host/Setlists/`: cliente, búsqueda en la biblioteca (`SongMatcher`) y
  ubicación en Servicio; tabla local `setlist_songs`. Reglas en `docs/decisions.md`.
- `SongStore.CreateWithId`: la sync mira qué hay en la nube antes de subir una
  canción con id de Music. Si las dos compus crearon lo mismo, no hay conflicto.
- Variable para pruebas: `RENUEVO_MUSIC_URL`.
- Prueba de punta a punta con el programa real, una copia de la biblioteca y la
  lista real del sábado 26 (con la fecha pasada a hoy): las 4 canciones en orden,
  la prédica al final, ninguna canción nueva ni letra cambiada; igual sin internet.
  En la copia, «Digno eres tú» y «Abba Padre» se agregaron a mano: la compu
  todavía no las había bajado de la base compartida.
- Verificación: dotnet 223/223, vitest 62/62, Playwright 112/113 (la vista previa
  de video falló en la corrida completa y pasó 2 de 2 sola; no es de este cambio).
- Publicada como **v0.1.49** (release.ps1 + GitHub con gh, huellas comparadas, verificada como latest).
- **Falta**: probar en la compu del templo (sábado 2026-12-26):
  1. Abrir Presenter con internet, esperar que baje la versión, cerrar y abrir.
     En Ajustes tiene que decir 0.1.49.
  2. Al minuto o dos, en Servicio: dos o tres, Digno eres tú, Abba Padre, ya no
     soy esclavo y la prédica al final, si la mandaron.
  3. Lo de reuniones anteriores se saca con la ×. «Vaciar» con la lista ya adentro
     también saca las canciones nuevas, y no vuelven solas.
- A confirmar con el dueño: si la reunión de niños sigue sin entrar.

## Ícono nuevo: silueta con netbook (2026-12-26, v0.1.50)

- Reemplaza al sello con líneas en `src/host/app.ico` y `src/ui/public/icons/` (misma familia
  que Music y Media). Parche hecho en Claude Duet, pedido por el dueño.
- La pantalla de arranque sigue dibujando el sello anterior (`PresenterMark`): no se pidió cambiarla.
- `app.ico` llega a 64 px más el de 256 px; revisado en 16, 32, 48 y 64 px.
- Verificación: dotnet 223/223, vitest 62/62; el programa armado abre con datos de prueba y sirve
  los íconos nuevos. No se corrió Playwright: solo cambian imágenes.
- Con autorización expresa del dueño se subieron a GitHub los commits que estaban solo en la compu.
- **Falta**: ver el ícono en la compu del templo. Windows puede mostrar el viejo un rato en los
  accesos directos.

## Pantalla de arranque con la silueta nueva (2026-12-26, v0.1.51)

- `PresenterMark` dibuja `icon-512.png` (embebido en el programa) con esquinas redondeadas; ya no
  dibuja el sello con líneas. Test nuevo en `PresenterMarkTests` (lugar, esquinas y colores).
- Verificación: dotnet 222/222 (un test reemplaza a los dos del sello), foto de la pantalla
  revisada y el programa armado abre con datos de prueba. La UI no cambió.
- Publicar antes de la reunión del 26/12: decisión del dueño.
- **Falta**: verla en la compu del templo.

## Videos en loop desde Renuevo Media (2026-12-26, v0.1.52)

- `src/host/Videos/`: cliente y servicio; conectado en `Program.cs`. Reglas en
  `docs/decisions.md`. Variable para pruebas: `RENUEVO_VIDEOS_URL`. Sin
  dependencias, tablas ni pantallas nuevas. Hecho en Claude Duet y probado acá, en Windows.
- Verificación: build sin errores, dotnet 235/235, vitest 62/62, Playwright 113/113 (en dos
  partes con bases nuevas; el test de OBS sin sonido se salteó por no haber un video
  previo y pasó al repetirlo).
- A la vista, con datos aparte y un sitio local, en el build de prueba y en el programa
  empaquetado: salen los avisos «Para hoy…» y «Llegó el video…», los dos videos quedan en
  Videos con miniatura, nada se proyecta solo, al tocarlo sale al aire en loop, y al
  borrarlo y reabrir no vuelve ni se baja de nuevo. Se miró en Chromium, no en la ventana del programa.
- Web (rama `claude/videos-presenter` de renuevo-media, 3949cad): lint, tsc y build bien;
  tests 312/313. El que falla (`routes.test.ts`, «ninguna ruta queda abierta») es anterior
  y falla solo en Windows, por las barras de las rutas; con las barras normalizadas pasa.
  El dueño lo supo y aprobó publicar igual.
- Publicada como **v0.1.52** (release.ps1 + GitHub con gh, 6 huellas comparadas, verificada como latest).
- **Falta**: que la web publique la lista (hoy da 404) con un video aprobado, y probar en la compu del templo.

### Cómo volver a la 0.1.51

Las canciones, los medios y los ajustes no se tocan: la 0.1.52 no cambió la base. No se ensayó.

1. En GitHub, para que ninguna compu vuelva a tomar la 0.1.52:
   `gh release edit v0.1.52 --draft=true` y `gh release edit v0.1.51 --latest`.
2. En esta compu, copiar los archivos de `releases\indices-0.1.51\` a `releases\`.
3. En cada compu: cerrar Presenter, bajar `RenuevoPresenter-win-Setup.exe` de la v0.1.51 en
   GitHub, ejecutarlo y comprobar en Ajustes que diga 0.1.51.

## Dirección nueva de Renuevo Music (2026-12-26, v0.1.53)

- `SetlistClient.DefaultSite` pasa a `https://music.elrenuevo.ar`. Presenter no sigue redirecciones.
- La anterior (`renuevo-music.vercel.app`) tiene que seguir respondiendo en `/api` mientras haya
  compus con la 0.1.52 o anterior. Hoy las dos dan la misma respuesta.
- **Falta**: avisarle a Misael cuando la 0.1.53 esté instalada en el templo.

## Buscador de videos e imágenes por nombre (2026-12-26, v0.1.53)

- Pedido del dueño: con muchas miniaturas cuesta encontrar un video. `lib/search.ts` y el campo en
  `MediaPanel.tsx`. Busca en todas las carpetas, sin importar tildes, mayúsculas ni el orden de las
  palabras; primero el nombre exacto. Escape o la ✕ lo limpian; tocar una carpeta sale de la búsqueda.
- Verificación: vitest 68/68, Playwright 114/114, dotnet 235/235 (con el cambio de dirección de Music;
  el buscador no toca el host). Capturas revisadas en 1920, 1366 y 1024 px de ancho.
- El programa empaquetado, con datos aparte: encuentra el video y trae las 4 canciones del sábado
  26 en orden desde `music.elrenuevo.ar`.
- Publicada como **v0.1.53** con el sí del dueño (release.ps1 + GitHub con gh, 6 huellas comparadas,
  verificada como latest). Para volver a la 0.1.52: los pasos de «Cómo volver a la 0.1.51», con
  esos números y `releases\indices-0.1.52\`.
- El dueño lo probó y anda bien (2026-12-26).
- **Falta**: verlo en la compu del templo, con Ajustes en 0.1.53.

## Letra de «Tu Nombre es Cristo» (2026-12-26)

- Con el sí del dueño, «Confiesen» pasó a «Confiese» en «Todo ser creado…». Se guardó por la API del
  programa abierto, con respaldo previo; comparada con él, no cambió ninguna otra canción. Sincronizada,
  sin conflictos. Una corrección hecha en Renuevo Music no llega a la letra que Presenter ya tiene.
- El respaldo está fuera del repo: `C:\Users\pmpel\renuevo-presenter-letras\`.
- **Falta**: ver que le haya llegado a la compu del templo antes del domingo 27/12.

## Opciones de medios, clic derecho y etiquetas (2026-12-26, v0.1.54)

- Botón **Opciones** al lado de «+ Agregar»: ocupa el lugar de la hora hasta «Aplicar cambios».
  Más nuevos, más viejos, más usados o por nombre; para videos e imágenes, solo videos o solo
  imágenes. Tocar Opciones otra vez o Esc cierra sin aplicar. El orden se guarda en cada compu.
- **Clic derecho** en una miniatura: carpeta y etiquetas; se guarda al tocar Aceptar. Las etiquetas
  se ven en la miniatura y arriba de la lista filtran.
- Host: columnas `uses` y `created_at` en `media` (locales) y tabla `media_tags`. Las etiquetas se
  sincronizan en `app_settings.media_tags`, aparte de las carpetas: una compu con una versión
  anterior reescribe `media_folders` y las borraría. Los usos se cuentan desde esta versión.

## Freno al cambiar de fondo (2026-12-26, v0.1.54)

- Causa: la primera vez que se toca un video, el host arma su copia chica con FFmpeg. Salía uno por
  video, varios a la vez, y `-threads 1` limitaba solo la escritura: al leer usaban todos los núcleos.
- Arreglo en `MediaConverter`: de a una copia por vez y un solo núcleo también al leer. La
  optimización de un video subido tampoco lee ya con todos.
- Medido con 5 videos reales (20 a 136 MB), 2 vueltas, Edge, 8 núcleos: el peor cambio pasó de
  7456 ms a 916 ms, y la CPU de 97-100 % a 27-44 %.
- **Falta**: probarlo en la compu donde pasaba.
- Verificación de las dos cosas: dotnet 247/247, vitest 71/71, Playwright 116/116.

## Monitor de recursos en segundo plano (2026-12-26, v0.1.54)

- `src/host/Telemetry/`: cada 5 s mide procesador (compu, app, páginas, FFmpeg, PowerPoint) y memoria;
  resume por minuto. Anota cada freno de 400 ms o más: `ventana` (no responde), `operador` y `salida`
  (la página se trabó), `fondo` (tardó en verse) y `pedido` (el host tardó), con el fondo en uso y la
  carga del momento. También los cuadros perdidos del video. Sin letras ni títulos. No mide la GPU.
- Sin ventana propia: un renglón en Ajustes, al lado de la versión, con los últimos frenos en el globo.
- Guarda por minuto en `%APPDATA%\RenuevoPresenter\telemetry` y sube al cerrar (tope 3 s) las últimas 10
  sesiones a `app_settings.telemetry_<compu>`; lo que no pudo subir, sube al minuto de volver a abrir.
- **Para leerlo**: `powershell -ExecutionPolicy Bypass -File scripts\telemetria.ps1`. Solo lee.
- Verificación: dotnet 255/255, vitest 73/73, Playwright 117/117. Con la ventana real, datos aparte y una
  nube de mentira: en reposo la app usa menos del 1 % del procesador, y al cerrar sube y termina en 0,2 s.
- Para volver a la 0.1.53: los pasos de «Cómo volver a la 0.1.51», con esos números y
  `releases\indices-0.1.53\`. Las columnas y la tabla nuevas no molestan a la versión anterior.
- **Falta**: ver en el templo que suba de verdad, con `scripts\telemetria.ps1`.

## Sincronización entre todas las compus de la iglesia (2026-12-26, v0.1.55)

Reporte del dueño: lo que se carga en una compu no aparece en las otras. Pedido: que al abrir, todas
reciban lo de todas, solo entre las que tienen el mismo código de iglesia.

- **Lo subido tarde no bajaba nunca**: cada compu pedía «lo posterior a lo último que vi», pero la fecha
  era la de la edición y no la de la subida. Lo que una compu cargó sin internet en octubre y subió en
  diciembre quedaba invisible para las demás: en esta faltaban 8 imágenes y 15 canciones, y 7 tenían la
  letra vieja. Ahora viaja la fecha del envío y, al abrir y cada 10 minutos, se compara la lista entera.
- **Un archivo con problemas frenaba a todos los que venían atrás**. Ahora se saltea y se anota.
- **En una compu nueva el código no alcanzaba**: había que escribir también la dirección y la clave de la
  nube. Ahora vienen en el instalador (decisión 8; las pone `release.ps1`, solo si la clave es la
  pública) y sincroniza apenas se escribe el código, sin reiniciar. Con otro código no baja ni sube nada.
- El monitor guarda cómo viene la sincronización de cada compu (`scripts\telemetria.ps1`).
- Siguen sin viajar los videos de más de 50 MB (límite del plan gratis; dicen «SOLO LOCAL»). Lo eliminado
  de los medios se elimina solo en esa compu, como estaba decidido.
- Verificación: dotnet 259/259, vitest 73/73, Playwright 116/117 (la recarga de OBS falló una vez y pasó 2 de 2
  al repetirla: intermitente). Con la nube real en solo lectura: la copia de esta compu quedó completa (618
  canciones, 8 imágenes nuevas) y una compu vacía no bajó nada sin código ni con otro, y sí con el bueno.

## Ordenar en carpetas, fondo por canción y «más usados» de verdad (2026-12-26, v0.1.56)

- **Ordenar**: clic derecho en «Videos» o «Imágenes» (o clic en la que ya está elegida) ofrece solo
  «Ordenar», que abre una ventana (`MediaSorter.tsx`): carpetas a la izquierda y archivos a la derecha. Con
  el clic derecho apretado se recuadran varios y se arrastran juntos. El clic derecho sobre un archivo queda
  solo para las etiquetas.
- **Editor de canciones**: cuadro de la letra 1 cm más angosto. «Predeterminar fondo», al lado de Formato,
  abre una tira de 3 cm con los videos; al estirarla los videos crecen lo mismo que la mano. El elegido se
  pone solo cuando la canción sale en vivo; si después se elige otro a mano, queda ese. Se comparte entre las
  compus (`song_backgrounds` en `app_settings`).
- **Más usados**: contaba toques, por separado en cada compu y recién desde la 0.1.54. Ahora cuenta en
  cuántos días se usó cada fondo (un minuto o más en pantalla) y suma todas las compus (`media_uses`, al abrir
  y cada 10 minutos). Lo contado por la 0.1.54/55 pasa como un día. De antes no hay registro.

## Botón «Buscar actualización» y descarga que sigue donde quedó (2026-12-26, v0.1.56)

- Pedido del dueño: una tercera compu no se actualizaba y la app no decía por qué. Causa sin confirmar.
- Ajustes, abajo: botón «Buscar actualización» con el avance («Bajando la v0.1.56: 40 %») o el motivo si falla.
  Una copia sin instalador lo avisa. Sigue buscando sola al abrir y cada hora, y se instala al cerrar.
- `ResumableDownloader`: lo bajado queda en `%APPDATA%\RenuevoPresenter\updates` y la próxima vez sigue desde ahí,
  también después de un corte de internet. Velopack comprueba la huella del archivo terminado.
- Ordenar mueve el grupo en un solo pedido (`/api/media/move`): de a uno en paralelo, a veces fallaba alguno.

## El servicio sale al costado (2026-12-26, sin publicar todavía)

- Pedido del dueño: ya no es una ventana suelta. «Servicio» lo despliega de izquierda a derecha sobre la zona
  de las letras, desde las pestañas hasta la mitad, y lo esconde al tocar de nuevo (`ServiceDrawer`).
