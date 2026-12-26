# Decisiones de diseño — Renuevo Presenter v2

Registro de decisiones cerradas durante la fase de diseño conversacional.
Cada tópico se cierra explícitamente; las decisiones listadas no se reabren
salvo pedido expreso del dueño del producto.

## Contexto

- Reinicio desde cero. El repositorio anterior (`renuevo-presenter`, WPF/.NET 10)
  es solo referencia de decisiones previas; no se continúa ni se modifica.
- Uso interno exclusivo. Las licencias no condicionan ninguna elección; el
  criterio es rendimiento y calidad del resultado.
- El código lo escribe y mantiene Claude Code CLI (Fable 5). El dueño del
  producto aporta criterio de producto y de desarrollador, no revisa código.
- Equipo de referencia (donde corre Claude Code y donde se valida todo):
  Intel Core i5-8350U, Intel UHD Graphics 620, 16 GB RAM, Windows 11,
  segundo monitor conectado. Si funciona bien ahí, se considera aprobado.
- Restricciones que se mantienen: la proyección nunca depende de internet;
  no se incluyen biblias protegidas ni medios del usuario en el repositorio;
  ninguna edición muta silenciosamente contenido ya proyectado; ningún
  conflicto de sincronización se resuelve sobrescribiendo sin confirmación.

## 1. Stack — CERRADO (2026-08-22)

1. **UI**: SolidJS + TypeScript + Vite. Una sola base de UI para operador,
   salida pública, salida de escenario y editor LAN. Elegido por rendimiento
   (reactividad fina, sin virtual DOM, runtime mínimo).
2. **Host de escritorio**: .NET 10 (C#) con WebView2 usando el runtime del
   sistema. .NET gestiona ventanas, monitores, procesos y acceso a disco;
   toda la interfaz es web. Sin WPF/XAML para UI.
3. **Reproducción**: `<video>` e `<img>` nativos de Chromium con
   decodificación por hardware; transiciones con CSS/Web Animations.
   Contrato único host → ventana de salida (estado de proyección) para
   mantener las salidas reemplazables.
4. **Códec de video**: HEVC (x265) por defecto por menor peso. Requiere la
   extensión "HEVC Video Extensions" de Microsoft; el instalador la instala
   y la app verifica soporte al arrancar. Si no hay soporte, la ingesta cae
   a H.264 y lo informa. AV1 descartado (sin decodificación por hardware en
   UHD 620).
5. **Ingesta de medios**: FFmpeg externo en cola de segundo plano, nunca
   durante una proyección activa. Video: x265 CRF ~22, máximo 1080p30, AAC
   128 kbps. Imágenes: WebP calidad ~82, lado mayor 1920 px. Hash del
   original para evitar reprocesar duplicados.
6. **Datos**: Supabase (Postgres + Storage + Realtime) como fuente de verdad
   compartida. SQLite local como réplica completa del catálogo; la
   proyección solo lee datos y archivos locales. Sincronización incremental
   (pull al inicio y por Realtime, push en cola), borrado lógico,
   conflictos resueltos por el operador. Medios descargados a caché local
   por hash; un medio no descargado no puede ponerse en vivo.
7. **Acceso**: sin login por usuario. Un código de acceso único por iglesia,
   escrito una vez en el primer arranque y validado en las políticas de
   Supabase; sin él, la clave anónima no permite leer ni escribir.
   Cambiarlo en Supabase invalida todas las instalaciones.
8. **Secretos**: URL y clave anónima de Supabase inyectadas al compilar
   desde variables de entorno / secrets de CI; nunca en el repositorio.
   `.env.example` sin valores y chequeo en CI que falla si aparece una
   clave en el código.
   Desde la 0.1.55 las pone `release.ps1`: en una compu nueva alcanza con el código de
   iglesia (pedido del dueño, 2026-12-26). Lo escrito en Ajustes tiene prioridad.
9. **Biblias**: importador del formato Beblia XML
   (`<bible><testament><book number><chapter number><verse number>`),
   con tabla propia de nombres y abreviaturas en español (los libros van
   solo por número). Se importan una vez y se suben convertidas al Storage;
   el repositorio no contiene biblias.
10. **Editor LAN**: ASP.NET Minimal API en el mismo proceso de la app,
    sirviendo la misma UI web.
11. **Distribución**: repositorio público en GitHub. Velopack genera un
    instalador único self-contained ("siguiente, siguiente, listo") que
    incluye FFmpeg y el bootstrapper de WebView2. Auto-update desde GitHub
    Releases con paquetes delta, descargado en segundo plano y aplicado
    solo al reiniciar la app, nunca durante una sesión abierta.
12. **Verificación**: `dotnet build` / `dotnet test`, `vitest`, Playwright
    con screenshots sobre las páginas web, y un script de métricas sobre la
    app real (arranque < 3 s, 60 FPS estables en proyección con cruce de
    video, latencia operador → salida < 1 frame). Se ejecuta en cada etapa
    y queda registrado en `progress.md`.

## 2. Arquitectura — CERRADO (2026-08-22)

1. **Proceso y ventanas**: un solo proceso .NET. Tres ventanas contenedoras
   WinForms (host mínimo de WebView2), cada una con un WebView2 sobre la
   misma app web en rutas distintas: `/operator`, `/output/public`,
   `/output/stage`. Mismo entorno WebView2 (un solo pool Chromium). El host
   asigna ventanas a monitores y maneja conexión/desconexión de pantallas;
   la UI web nunca sabe de monitores.
2. **Servidor único**: el ASP.NET Minimal API in-process sirve todo:
   estáticos de la UI compilada, API REST de datos y hub WebSocket de
   estado en vivo. Las tres ventanas cargan de `http://127.0.0.1:<puerto>`;
   el editor LAN es la misma URL desde otra máquina. PostMessage de WebView2
   solo para lo estrictamente nativo (monitores, diálogos de archivos).
   Cualquier navegador que abra una ruta de salida es una salida válida
   (plan B: tablet como pantalla de escenario).
3. **Contrato host → salida**: el host mantiene un único `ProjectionState`
   (JSON chico: ítem y slide actual con texto resuelto, fondo por hash,
   tema, slide siguiente, flags blank/logo/clock). En cada cambio emite el
   estado completo por WebSocket — nunca diffs — y las salidas renderizan
   de forma idempotente.
4. **Snapshot al poner en vivo**: al pasar un ítem a proyección su contenido
   se copia dentro del estado; ediciones posteriores no tocan lo proyectado.
   `ProjectionState` guarda copia, no referencia a la base. El detalle de
   aviso/recarga de "versión más nueva" se define en Funcionamiento.
5. **Módulos del host .NET**: `Shell` (ventanas, monitores, ciclo de vida),
   `Server` (API + estáticos + WebSocket), `Projection` (estado y snapshot),
   `Data` (SQLite: canciones, listas, biblias, medios, colas), `Sync`
   (pull/Realtime/push, conflictos, caché de medios), `Ingest` (cola
   FFmpeg persistida, pausada con proyección activa), `Update` (Velopack).
6. **UI SolidJS**: una sola app Vite con rutas `operator`, `output/public`,
   `output/stage`, `editor`. El renderizador de slides es un único módulo
   compartido por salida pública, previa del operador y miniaturas: la
   previa es exactamente lo que sale. Módulos de soporte: cliente WebSocket
   con reconexión, cliente REST, formularios de edición.
7. **Modelo de datos** (corregido al cerrar Funcionamiento): se sincronizan
   únicamente **canciones, biblias y medios**. `songs` (uuid, título,
   slides de texto plano ordenados — sin tipos de sección —, `updated_at`,
   `deleted_at`), `media` (hash, tipo, archivo procesado,
   dimensiones/duración, estado). Biblias: metadata en Postgres,
   versículos como archivo en Storage importado a SQLite (no se
   sincronizan fila a fila). **Local puro sin sync**: la lista de SERVICIO
   (acceso directo a canciones y pptx de la reunión), los archivos pptx,
   monitores, código de acceso, cola de push, cola FFmpeg, estado de caché.
   Agregado por el dueño (2026-11-17): las **carpetas de medios** también
   se sincronizan (documento `media_folders` en `app_settings`, combinado
   entrada por entrada) y, desde 2026-12-26, sus **etiquetas** (documento
   `media_tags`); **eliminar un medio es local** a la compu donde
   se pide, no toca la nube ni la otra compu.
8. **Flujo de sincronización**: pull delta por `updated_at` al arrancar,
   Realtime después; sin internet la app opera 100 % con SQLite + caché.
   Toda escritura local va a SQLite y a una cola de push persistida; si el
   remoto cambió desde la base leída se marca conflicto y decide el
   operador. La sync de metadata dispara descargas de medios por hash; un
   medio sin caché completa no puede ponerse en vivo.
9. **Editor LAN**: sin módulo propio; son las rutas `editor` del mismo
   servidor escribiendo por la misma API REST → SQLite → cola de push.
   El control de acceso se define en Funcionamiento.

## 3. Funcionamiento — CERRADO (2026-08-22)

1. **Contenido en vivo editado**: cartel "hay una versión más nueva" con
   botón "Actualizar" → recarga el snapshot manteniendo la posición (misma
   estrofa) y actualiza la pantalla al instante. Si la edición eliminó el
   slide actual, se queda en el anterior que sobreviva.
   **Cambiado por el dueño (2026-11-17)**: sin cartel ni botón; al guardar,
   la proyección toma la letra nueva sola. Si se corrigió el slide actual
   sin agregar ni quitar slides, se queda en ese mismo slide. "Limpiar"
   queda como estaba.
2. **Editor LAN**: protegido con el código de iglesia, escrito una vez por
   dispositivo y recordado. Alcance: crear, editar y borrar canciones,
   nada más (ni medios, ni biblias, ni servicio, ni proyección).
3. **Carga de canciones**: editor tipo bloc de notas de texto plano; línea
   en blanco = nuevo slide; sin tipos de sección ni detección inteligente.
   Doble vista en vivo: texto a la izquierda, slides renderizados a la
   derecha con el renderizador real de la salida; en pantalla angosta las
   vistas se apilan o alternan (responsivo, mismo editor). Guardar
   requiere solo título + letra; cero metadata.
4. **Vista del operador**: layout tipo ProPresenter (3 columnas
   horizontales, 2 franjas verticales). Columna izquierda: arriba la lista
   de SERVICIO, abajo buscador de canciones con filtrado en vivo por
   título y por palabras de la letra. Se agrega arrastrando del resultado
   al servicio; se reordena arrastrando; botones para vaciar la lista
   completa o eliminar ítems de a uno. El servicio admite canciones y
   pptx, y es solo local.
5. **Avance y pánico**: avance por clic en diapositiva o flechas del
   teclado. Dos botones de pánico: pantalla negra y limpiar diapositiva
   (queda solo el fondo).
6. **PPTX**: se reproduce con PowerPoint real vía COM (animaciones,
   transiciones y videos tal cual), en ventana sin borde fullscreen sobre
   la salida pública; la app controla el avance. Requiere PowerPoint
   instalado; LibreOffice descartado. Escenario: plan A, captura de la
   ventana del slideshow (API de captura de Windows) + reloj superpuesto;
   plan B si tironea en la UHD 620, imagen fija de la diapositiva actual +
   reloj (las imágenes se exportan igual al importar, para la grilla del
   operador). Botón "Agregar PPTX" en la lista de SERVICIO. El archivo no
   se sube a la nube.
7. **Biblia**: dos caminos de búsqueda — select libro → capítulo, o
   búsqueda libre que matchea referencia o texto del versículo listando
   resultados al escribir. El capítulo se ve como slides de versículos y
   se avanza/retrocede de a uno con clic o flechas. Versiones: RVR1960,
   NTV, NVI, TLA, con selector siempre visible (se usa seguido en vivo);
   cambiar de versión conserva el pasaje actual.
8. **Medios**: panel con dos pestañas (videos / imágenes), botón agregar y
   arrastrar-y-soltar; cada medio muestra el progreso de la cola de
   optimización hasta quedar listo. El fondo se cambia al vuelo.
9. **Salida de escenario**: slide actual en grande + slide siguiente +
   reloj. En pptx, ver punto 6.
10. **FreeShow**: migración de una vez, pero el importador queda como
    función permanente re-ejecutable. Etiquetas de sección descartadas
    (slides planos).
11. **Monitores**: la app recuerda la asignación y arranca directo; si
    falta un monitor, esa salida no se abre y se avisa. Configuración solo
    en ajustes, sin asistente.
12. **Conflictos de sync**: cartel con las dos versiones lado a lado y dos
    botones — "quedarme con la mía" / "quedarme con la otra". Sin merge ni
    historial.

## 4. Interfaz — CERRADO (2026-08-22)

1. **Estilo**: tema oscuro moderno con referencia visual ProPresenter.
   Paleta cálida sobre base #131110, acento naranja tipo ProPresenter
   (#FF6A1A), tipografía Outfit. Tipografía y botones grandes (objetivos
   táctiles mínimos de 44 px), sin desperdiciar espacio, sin fuentes ni
   controles chicos.
2. **Layout del operador**: barra superior (logo, píldora de estado EN
   VIVO con ítem y slide, reloj grande, botones de pánico). Tres columnas:
   izquierda = lista de SERVICIO (con Vaciar, quitar de a uno y botón
   Agregar PPTX) + buscador de canciones con filtrado en vivo; centro =
   pestañas Canciones / Biblias / Presentaciones con la grilla de slides
   clickeable (slide en vivo resaltado en naranja, cartel "versión más
   nueva" con botón Actualizar cuando corresponde); derecha = preview de
   salida pública, preview de escenario, fondo actual, y controles
   rápidos de pantalla. Footer = panel de medios con pestañas Videos /
   Imágenes, botón Agregar + arrastrar-y-soltar y progreso de
   optimización por medio.
3. **Presentación de letras**: posición conmutable arriba / medio /
   abajo; caja negra contenedora activable o eliminable; letra siempre
   blanca. Controles rápidos (posición + caja) sobre la preview de salida
   pública; fuente y tamaño completos en Ajustes. Se sincronizan entre
   instalaciones: fuente, tamaño de letra y posición. El editor de
   canciones marca visualmente los slides que superan 2-3 líneas, sin
   bloquear.
   *Cambio del dueño (2026-11-18)*: sobre la preview de salida pública van
   tres botones que abren sus opciones: **Bordeado** (la caja, ahora de
   cualquier color), **Transición letras** (canciones y versículos) y
   **Transición medios** (fondos y PowerPoint); las transiciones son
   opcionales y arrancan en "Ninguna". La posición arriba / medio / abajo
   pasó a Ajustes. El video de fondo tiene botones Loop y Silenciar.
4. **Autoajuste de texto**: en biblia, versículo grande y referencia +
   versión (ej. NTV) en tamaño menor; el texto se autoajusta al espacio
   disponible para que un versículo largo nunca se desborde de pantalla.
   En canciones, el tamaño configurado es el máximo y se reduce solo si
   el texto no entra.
5. **Control remoto de operador (celular)**: misma URL del servidor
   embebido en la LAN, protegido con el código de iglesia. Vista
   simplificada pensada para el pulgar: SERVICIO como chips horizontales,
   grilla de slides en dos columnas, búsqueda rápida de pasaje, botones
   de pánico y Anterior / Siguiente grande (Siguiente dominante en
   naranja). Sin medios, fondos ni edición. Con pptx en vivo, avanza
   igual (el host manda la orden a PowerPoint) y navega con las imágenes
   fijas de las diapositivas.
6. **Mockup aprobado** como referencia visual de todo lo anterior
   (operador Canciones, operador Biblias y Remoto celular):
   https://claude.ai/code/artifact/8db68ea0-efe6-4849-9e47-7c2a437883cb

---

Fase de diseño conversacional completa: los cuatro tópicos (Stack,
Arquitectura, Funcionamiento, Interfaz) están cerrados. La implementación
arranca solo con la orden explícita del dueño del producto, generando
primero `docs/plan.md` por etapas con criterios de verificación.

## Ajustes del dueño tras la prueba física (2026-08-22)

1. **La cola FFmpeg ya no se pausa con proyección activa** (anula la
   parte correspondiente de la decisión 5 del Stack): la optimización
   corre siempre, con el proceso FFmpeg en prioridad baja de CPU para no
   competir con la proyección.
2. **Toggle EN VIVO / APAGADO** en la barra superior del operador: corta
   o restablece todas las salidas (pública y escenario, negro total sin
   reloj); también cierra el slideshow de PowerPoint si estaba activo.
3. **Deslizadores de tamaño de miniaturas**: uno para la grilla central
   (canciones/biblias/presentaciones, 2 a 6 columnas) y otro para el
   panel de medios (ancho 120-280 px). Preferencia local por equipo, no
   sincroniza.
4. El campo del código de acceso acepta teclado completo (el código
   puede tener letras).
5. La ventana principal de PowerPoint se minimiza durante el slideshow y
   nunca pregunta por guardar cambios.

## Presentaciones enviadas desde elrenuevo.ar (pedido del dueño, 2026-12-22)

Cambia las decisiones 2.7, 3.4 y 3.6: el servicio y los PPTX dejan de ser solo
locales. Lo que se sube al panel del sitio llega solo a cada compu. Plan y
contrato: `docs/superpowers/plans/2026-12-22-envio-al-presenter.md` del repo
`elrenuevo_app`.

1. **Nunca se proyecta sola**: solo aparece en Servicio, el día de su fecha. Lo
   que está al aire no se cambia, no se borra y no se reemplaza.
2. El host pregunta al sitio al abrir y cada 60 s, con el código de iglesia ya
   guardado. No hay nada que configurar. Baja también lo de los 7 días
   siguientes, así el día de la reunión no hace falta internet.
3. Una **corrección** ocupa el lugar de la anterior y la vieja se borra del disco
   recién cuando no está al aire. Si la nueva no se puede abrir, queda la vieja.
4. Lo que el operador saca de Servicio no vuelve, salvo que llegue otra versión.
5. Si la quitan en el panel antes de su día, no entra. Si ya entró a Servicio,
   la saca el operador: una respuesta rara del sitio no puede vaciar la lista.
6. Los .zip los importa la ventana del operador (los apuntes salen del HTML con
   el mismo código que una carpeta a mano); los .pptx, el host, y esperan si hay
   un PowerPoint en vivo.
7. El código de iglesia viaja solo al sitio, nunca a la dirección del archivo.

## Lista de canciones desde Renuevo Music (pedido del dueño, 2026-12-25)

Lo mismo que las presentaciones de elrenuevo.ar, para las canciones: la lista
armada en Renuevo Music aparece sola en Servicio el día de la reunión.
Contrato: `GET https://music.elrenuevo.ar/api/presenter/servicios`, sin
código de iglesia ni otra credencial. Código: `src/host/Setlists/`.

1. **Nunca se proyecta sola** y lo que está al aire no se toca. Se consulta al
   abrir y cada 60 s; los próximos 7 días quedan guardados y el día de la
   reunión no hace falta internet.
2. Las canciones entran en su orden y **antes de la prédica**, llegue cuando
   llegue. Lo que ya estaba en Servicio queda donde estaba.
3. Cada canción se busca en la biblioteca por id, después por título (sin
   mayúsculas, acentos ni signos) y después por letra casi igual (80 % de pares
   de palabras en común). Si no está, se crea con el id de Music. **La letra de
   una canción que ya existe no se cambia nunca.**
4. No se crea nada hasta que baje la biblioteca compartida (o pasen 2 minutos
   sin lograrlo): si no, una canción recién cargada en otra compu se duplicaría.
5. Sin letra y sin estar en la biblioteca: aviso al operador, no se crea vacía.
6. Lo que saca el operador no vuelve y lo que reordena queda así. Si cambian la
   lista en Music, entra lo nuevo y sale lo quitado, pero solo si lo puso este
   mecanismo y no está al aire. Una respuesta vacía o rara no saca nada.
7. Cambiar solo el **orden** en Music después de que la lista entró no reordena
   Servicio: podría pisar lo que acomodó el operador.
8. La reunión de niños (`domingo_ninos`) no entra: es a la misma hora que la
   general. A confirmar con el dueño.

## Videos en loop desde Renuevo Media (pedido del dueño, 2026-12-26)

Los videos en loop que se arman para una reunión llegan solos a cada compu. A
mano queda solo avisar a los chicos por WhatsApp. Contrato:
`GET https://media.elrenuevo.ar/presenter/videos.json`, pública, sin código de
iglesia ni otra credencial; el `.mp4` y su miniatura `.jpg` están al lado.
Cómo se cargan: `docs/videos-presenter.md` del repo `renuevo-media`. Código:
`src/host/Videos/`.

1. **Nunca se proyecta solo** y lo que está al aire no se toca. Se consulta al
   abrir y cada 5 minutos. Baja lo de hoy en adelante, así el día de la reunión
   no hace falta internet.
2. Queda en el panel de Videos con su título y fecha. No entra a Servicio: ahí
   no hay ítems de video. Un aviso dice cuándo llegó y, el día de la reunión,
   cuál es el de hoy.
3. **No usa el espacio de la base compartida**: entra ya sincronizado y ninguna
   compu lo vuelve a subir. Por eso no se cargan en Supabase.
4. Lo que el operador elimina no vuelve, salvo que llegue una corrección.
5. Una corrección (mismo id, otro archivo) reemplaza a la anterior, que se borra
   recién cuando no está al aire. Un video que cargó el operador no se toca.
6. Los de reuniones pasadas quedan; los elimina el operador si no los quiere.
