# Renuevo Presenter — diseño de la versión 1

Fecha: 2026-07-20

Estado: aprobado en conversación, pendiente de revisión del documento

Plataforma: Windows 11

## 1. Objetivo

Construir una aplicación de escritorio para una sola iglesia que proyecte canciones, pasajes bíblicos, imágenes y fondos de video con audio opcional. Debe seguir respondiendo en una computadora con Intel Celeron N3060 y 4 GB de RAM.

La aplicación controla tres pantallas:

1. Pantalla primaria del operador.
2. Salida pública 1920×1080 mediante el HDMI integrado.
3. Salida de escenario mediante un adaptador USB-HDMI.

La salida pública muestra texto sobre imágenes o videos. La salida de escenario muestra la diapositiva actual, la siguiente y un reloj `HH:mm`.

## 2. Principios

- La proyección nunca depende de internet.
- Ningún trabajo pesado se ejecuta durante una presentación.
- La salida pública recibe el HDMI integrado; la salida estática de escenario usa USB-HDMI.
- Una edición nunca modifica silenciosamente el contenido ya cargado en vivo.
- Ningún conflicto de sincronización se resuelve sobrescribiendo datos sin confirmación.
- El perfil compatible es el comportamiento predeterminado del equipo mínimo.
- Se usan capacidades nativas antes de agregar capas o dependencias.

## 3. Alcance de la versión 1

### Incluido

- Biblioteca y CRUD de canciones.
- Importación de canciones desde FreeShow `.show` y `.project`.
- Importación manual de Biblias XML.
- Reina-Valera 1960, NTV, NVI y TLA agregadas por el usuario mediante XML.
- Listas ordenadas de presentación.
- Ventanas independientes de operador, público y escenario.
- Imágenes y videos de fondo en bucle.
- Audio de fondo silenciado por defecto, activable por el operador.
- Conversión automática de video.
- Perfiles de video 720p y 1080p.
- Fundido a negro y fundido cruzado.
- Blackout público.
- Editor de canciones desde un navegador en la red local.
- Editor remoto con usuarios individuales.
- Sincronización offline-first de canciones mediante Supabase.
- Roles `admin` y `editor`.
- Recuperación de la sesión tras un cierre inesperado.

### Fuera de alcance

- macOS, Linux y dispositivos móviles nativos.
- NDI, captura de pantalla, streaming y grabación.
- Sincronización cloud de videos, imágenes o Biblias.
- Más de una salida pública o una salida de escenario.
- Marketplace, plugins, IA y traducción automática.
- Edición colaborativa carácter por carácter.
- Procesamiento de video durante una presentación.
- Importación de estilos, acciones, overlays o animaciones de FreeShow.

## 4. Stack

### Aplicación principal

- C#.
- .NET 10 LTS.
- WPF/XAML.
- `MediaPlayer` y `VideoDrawing` de WPF para reproducción y composición.
- `Microsoft.Data.Sqlite` para SQLite.
- `System.Text.Json` para documentos y configuración.
- ASP.NET Core Minimal API dentro del proceso para el editor LAN.

### Multimedia

- FFprobe para inspeccionar archivos.
- FFmpeg para normalizar y derivar videos.
- MP4, H.264, 30 FPS, `yuv420p` y AAC como formato interno.
- Se distribuirá una compilación de FFmpeg compatible con la licencia elegida para la aplicación, junto con sus avisos. El codificador preferido será Media Foundation H.264 desde FFmpeg para evitar depender de un componente GPL.

### Editor web

- HTML y CSS nativos.
- TypeScript.
- Vite.
- `@supabase/supabase-js`.
- Sin React, Zustand, Redux ni framework de componentes.
- El mismo frontend se entrega embebido para LAN y como sitio estático remoto.
- El sitio remoto se publica en Cloudflare Pages.

### Cloud

- Supabase Auth.
- PostgreSQL de Supabase.
- Row Level Security.
- No se usa Realtime como parte crítica de la presentación.

## 5. Arquitectura de ejecución

La aplicación WPF es el proceso principal. Mantiene una única sesión de presentación compartida por las tres ventanas.

```text
Ventana operador ───────┐
                       ├── PresentationSession ── SQLite
Ventana público ────────┤                         Biblioteca multimedia
Ventana escenario ──────┘                         Outbox de sincronización
```

El servidor LAN vive dentro del mismo proceso, pero sus solicitudes se procesan fuera del hilo visual. FFmpeg se ejecuta como proceso hijo únicamente cuando no hay proyección activa.

La pérdida del servidor LAN, internet o Supabase no afecta `PresentationSession`, las ventanas ni la reproducción local.

## 6. Pantallas

### Operador

Se adopta la distribución “Producción en vivo”:

- Columna izquierda: biblioteca, pestañas y búsqueda.
- Columna central: lista de presentación, secciones y diapositivas.
- Columna derecha: vistas previas pública/escenario, estado de pantallas y cola multimedia.
- Barra superior: estado de ambas salidas, audio y blackout.
- Barra inferior: atajos y perfil activo.

Atajos iniciales:

- `Espacio` o `Derecha`: siguiente diapositiva.
- `Izquierda`: diapositiva anterior.
- `Arriba/Abajo`: elemento anterior/siguiente de la lista.
- `B`: blackout público.
- `Esc`: no borra contenido; devuelve foco al operador.

### Público

- Resolución lógica 1920×1080.
- Capas: fondo, texto y oscurecimiento de blackout.
- El texto cambia sin reiniciar video ni audio.
- El contenido se limita a un área segura configurable.
- Texto bíblico y canciones usan el mayor tamaño que cabe dentro de los límites del tema.

### Escenario

Se adopta el diseño “Foco actual”:

- Diapositiva actual dominante.
- Diapositiva siguiente más pequeña debajo.
- Reloj `HH:mm` en el pie, sin segundos.
- Fondo negro y alto contraste.
- Sin imágenes, videos, animaciones ni audio.
- En la última diapositiva, “Siguiente” queda vacío.
- Nunca anticipa el próximo elemento de la lista.

## 7. Sesión y caché de presentación

Una canción, pasaje o elemento se convierte en una instantánea inmutable al seleccionarse.

La clave efectiva de caché es `(item_id, revision)`. Las modificaciones guardadas en SQLite aumentan la revisión, pero no mutan la instantánea activa.

Cuando el operador cambia de elemento y vuelve a seleccionar la canción:

1. Se consulta su revisión actual.
2. Se descarta cualquier instantánea de revisión anterior.
3. Se generan nuevamente secuencia y diapositivas.
4. La nueva versión queda disponible inmediatamente, sin reiniciar la aplicación.

## 8. Canciones y listas

Cada canción se guarda como un documento atómico con:

- `id` UUID.
- Título.
- Autor, compositor, editorial, copyright, CCLI, año y tonalidad cuando existan.
- Secciones únicas: verso, coro, puente y nombres personalizados.
- Diapositivas dentro de cada sección.
- Secuencia predeterminada de secciones.
- Tema y fondo predeterminados opcionales.
- Revisión, autor y fecha de modificación.
- Estado de borrado recuperable.

Un coro se almacena una sola vez y puede repetirse en la secuencia. Durante el vivo, el operador puede saltar directamente a cualquier sección.

Los cortes de diapositiva se determinan así:

1. Conservar cortes provenientes de FreeShow.
2. Respetar cortes manuales.
3. Si faltan, dividir por estrofas y límite de líneas.
4. Permitir mover, agregar o quitar cortes posteriormente.

La lista de presentación guarda referencias ordenadas a canciones, pasajes y medios; no duplica el contenido.

## 9. Importación desde FreeShow

FreeShow documenta `.show` como JSON y `.project` como JSON o ZIP con `data.json` y archivos opcionales.

El importador de la versión 1 acepta:

- Uno o varios `.show`.
- `.project` JSON.
- `.project`/`.zip` con `data.json`.

Se importan:

- Nombre y metadatos de canción.
- Grupos/secciones.
- Texto de diapositivas.
- Orden de secciones y diapositivas.
- Cortes existentes.

Se ignoran estilos CSS, overlays, acciones, transiciones y fondos enlazados. Los medios se importan por el flujo multimedia normal para asegurar su conversión.

Antes de confirmar se muestra una vista previa. Los posibles duplicados se detectan primero por CCLI y luego por título normalizado. El usuario elige `Omitir`, `Reemplazar` o `Importar como copia`; nunca se reemplaza automáticamente.

## 10. Biblias

La aplicación no incluye ni descarga traducciones protegidas. El usuario importa manualmente archivos XML obtenidos bajo su propia responsabilidad y permisos.

El importador de la versión 1 soporta el esquema usado por el repositorio Beblia: raíz `bible`, seguida por `testament`, `book`, `chapter` y `verse`, con números en atributos. Luego:

1. Analiza el XML sin ejecutar DTD ni resolver entidades externas.
2. Detecta nombre y abreviatura de versión.
3. Valida libros, capítulos, versículos y codificación.
4. Muestra versión y cantidad de libros antes de confirmar.
5. Importa en una transacción SQLite.

La estructura local normalizada contiene versión, libro, capítulo, número de versículo y texto.

Cada versículo genera una diapositiva y usa autoajuste para ocupar el mayor tamaño legible. Si no entra al tamaño mínimo, se divide en dos por el signo de puntuación más cercano al centro. Ambas partes conservan la misma referencia y se marcan internamente como `1/2` y `2/2`.

## 11. Multimedia

### Importación

1. El usuario selecciona un archivo.
2. FFprobe valida formato, duración, resolución, video y audio.
3. El archivo se copia a un directorio temporal administrado.
4. Si hay proyección activa, queda en estado `Pendiente` sin iniciar FFmpeg.
5. Al detener todas las salidas, FFmpeg genera el máster normalizado.
6. El resultado se valida nuevamente.
7. Se mueve atómicamente a la biblioteca y se registra en SQLite.
8. Un error elimina solamente el temporal; el original externo no cambia.

### Archivos internos

- Máster H.264 de hasta 1920×1080, 30 FPS.
- Variante H.264 1280×720, 30 FPS, generada bajo demanda.
- Audio AAC estéreo, 48 kHz, si el original tiene audio.
- Cada medio usa un UUID como nombre físico; no se implementa deduplicación en la versión 1.

### Perfiles

- `Bajo consumo`: reproduce la variante 720p y la escala a la salida 1080p.
- `Alta calidad`: reproduce el máster hasta 1080p.

Cambiar de perfil no altera el máster. Si falta la variante 720p, se agrega a la cola y el medio queda marcado como `Optimizando`; no se usa automáticamente en modo bajo consumo hasta terminar. El operador puede forzar el máster 1080p, pero esa reproducción queda fuera de la garantía del equipo mínimo.

### Bucle y audio

- Un fondo continúa al cambiar diapositivas.
- El bucle no reinicia por cambios de letra.
- El audio empieza silenciado.
- El operador puede activarlo y ajustar volumen.
- Se usa el dispositivo de audio predeterminado de Windows.
- Al cambiar de fondo, el volumen acompaña la transición visual.

### Transiciones

- `Compatible`, predeterminada: bajar opacidad a negro, detener el anterior, comenzar el nuevo y subir opacidad. Un decodificador activo.
- `Suave`: precargar un segundo `MediaPlayer`, reproducir ambos durante 400 ms y cruzar opacidades y volúmenes.

Los dos reproductores se crean una vez y se reutilizan. No se crean reproductores por diapositiva.

### Blackout

Al activar blackout público:

- Se oculta la imagen pública.
- Se pausa el video.
- Se silencia el audio guardando el volumen anterior.
- La pantalla de escenario no cambia.

Al desactivarlo se continúa desde la misma posición y se restaura el volumen anterior.

## 12. Edición LAN

El operador habilita explícitamente el editor LAN. La aplicación muestra dirección local y código temporal de emparejamiento.

El navegador:

1. Abre la web servida por la aplicación principal.
2. Inicia sesión con Supabase cuando hay internet.
3. Envía su identidad validada y el código temporal.
4. Recibe una sesión LAN de hasta 12 horas.

Si internet se corta después del emparejamiento, la sesión LAN continúa. No se puede crear una sesión individual nueva sin validar primero la identidad. El editor LAN escribe directamente en SQLite mediante la API local y agrega la operación a `outbox`.

Las solicitudes usan control optimista de revisión. Si la revisión cambió desde que el editor abrió la canción, el guardado se rechaza y exige recargar.

## 13. Supabase y edición remota

### Usuarios

- `admin`: administra usuarios, crea, modifica y elimina canciones.
- `editor`: crea y modifica canciones; no administra usuarios ni elimina.

Todos los cambios registran usuario y fecha. La aplicación local usa una identidad de dispositivo `local-operator` para cambios realizados directamente desde WPF.

### Documento cloud

La tabla `songs` contiene:

- `id` UUID.
- `title`.
- `search_text`.
- `payload` JSONB con metadatos, secciones, diapositivas y secuencia.
- `revision` entero.
- `sync_seq` bigint incremental.
- `updated_by` UUID.
- `updated_at` del servidor.
- `deleted_at` opcional.

Una función PostgreSQL aplica actualizaciones solamente cuando `revision` coincide con la revisión base y asigna la siguiente revisión y `sync_seq`. RLS limita acceso a usuarios autenticados y aplica los dos roles.

### Sincronización

SQLite mantiene:

- Copia local de canciones.
- `last_sync_seq`.
- `outbox` durable.
- Conflictos pendientes.

El sincronizador:

1. Descarga cambios cloud posteriores a `last_sync_seq`.
2. Aplica cambios sin operación local pendiente.
3. Marca conflicto si local y cloud partieron de la misma revisión base.
4. Sube `outbox` mediante actualización condicional.
5. Conserva en `outbox` errores transitorios.
6. Actualiza el cursor solamente después de una transacción local exitosa.

Una edición sincronizada no altera la instantánea proyectada. Se verá al volver a seleccionar la canción.

Los conflictos ofrecen:

- Conservar local.
- Conservar remoto.
- Guardar ambos, creando un nuevo UUID para la copia.

Los borrados usan `deleted_at`; no se eliminan físicamente durante la versión 1.

## 14. Fallos y recuperación

- Pantalla desconectada: la otra continúa; el contenido nunca se mueve automáticamente a otro monitor.
- Adaptador USB-HDMI desconectado: escenario se suspende y público continúa.
- Medio que no reproduce: público pasa a negro, se informa al operador y escenario continúa.
- Supabase caído: `outbox` persiste y vuelve a intentar con espera incremental.
- Editor LAN caído: la aplicación principal continúa; el servidor puede reiniciarse sin reiniciar las salidas.
- Importación inválida: no se modifica la biblioteca.
- Conflicto concurrente: se detiene solo la canción afectada, no toda la sincronización.
- Error de SQLite: se cancela la transacción y se muestra una acción de recuperación.
- Cierre inesperado: se ofrece recuperar lista, elemento seleccionado y configuración.

SQLite usa transacciones y WAL. Se crean hasta cinco respaldos rotativos antes de migraciones y al primer inicio de cada día con cambios.

## 15. Pantallas y configuración

Se guardan identificadores y posiciones de monitor, perfil multimedia, modo de fundido, tema, volumen y último setlist.

Al iniciar:

1. Se enumeran pantallas.
2. Se intenta encontrar cada pantalla previamente asignada.
3. Una salida ausente queda deshabilitada con alerta.
4. El operador la reasigna manualmente.

No se proyecta automáticamente sobre la pantalla del operador.

## 16. Seguridad

- El servidor LAN está desactivado por defecto.
- Se enlaza solo a la interfaz LAN seleccionada.
- El código de emparejamiento es aleatorio, de un solo uso y expira.
- Credenciales Supabase se envían únicamente a Supabase mediante HTTPS.
- La clave `service_role` nunca se incluye en WPF ni en el navegador.
- El frontend usa solamente la clave pública y RLS.
- Los XML deshabilitan DTD y entidades externas.
- ZIP de FreeShow se valida contra path traversal y límites de tamaño antes de extraer.
- FFmpeg recibe rutas como argumentos separados, nunca mediante una cadena de shell.

## 17. Objetivos de rendimiento

Equipo de aceptación: Windows 11, Intel Celeron N3060, 4 GB de RAM, público por HDMI y escenario por USB-HDMI.

- Inicio en menos de 5 segundos.
- Cambio de diapositiva visible en ambas salidas en menos de 100 ms.
- Fondo H.264 720p/30 estable durante dos horas.
- Menos de 350 MB de memoria para el proceso principal durante proyección.
- Memoria estable durante una prueba continua de dos horas.
- Edición LAN y sincronización sin congelar la salida.
- Blackout y recuperación sin pérdida de posición.
- Reconexión de escenario sin afectar al público.
- Cero procesos FFmpeg mientras alguna salida está activa.

El modo compatible debe cumplir todos los objetivos. El fundido cruzado es opcional en el equipo mínimo y se habilita manualmente cuando supera la prueba.

## 18. Verificación

### Checks automatizados mínimos

- Parser de FreeShow con fixtures `.show` y `.project`.
- Parser XML con archivo válido, XML malformado, DTD y versículo largo.
- División de versículos por puntuación.
- Secuencia de secciones repetidas.
- Invalidación de caché por revisión.
- Guardado concurrente rechazado.
- Pull, push, tombstone y conflicto de sincronización.
- Recuperación de `outbox` tras reinicio.

### Pruebas de integración

- Importar una biblioteca FreeShow real y comparar títulos, secciones y cortes.
- Editar desde LAN mientras una canción está proyectada y volver a seleccionarla.
- Editar local y remoto sin internet, reconectar y resolver conflicto.
- Fallar una conversión sin dañar el original ni la biblioteca.
- Desconectar y reconectar USB-HDMI.
- Blackout con audio activo.

### Prueba física obligatoria

Una sesión de dos horas en el equipo mínimo con video continuo, navegación, búsquedas, editor LAN, sincronización, blackout y reconexión de pantalla. Esta prueba decide si el perfil compatible está listo para usarse en vivo.

## 19. Orden de entrega

1. Prototipo de rendimiento: tres ventanas, video 720p, escenario y blackout.
2. Biblioteca SQLite, canciones, listas e importación FreeShow/XML.
3. Cola FFmpeg, perfiles, audio y ambos fundidos.
4. Editor LAN.
5. Supabase, usuarios, editor remoto y sincronización.
6. Recuperación, instalador y prueba física completa.

Cada etapa conserva una aplicación ejecutable. El prototipo de rendimiento ocurre primero para validar el riesgo principal antes de construir CRUD y cloud.

## 20. Referencias

- [WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/)
- [VideoDrawing y MediaPlayer](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/graphics-multimedia/drawing-objects-overview)
- [FreeShow `.show`](https://freeshow.app/docs/format-show)
- [FreeShow `.project`](https://freeshow.app/docs/format-project)
- [Supabase Auth](https://supabase.com/docs/guides/auth)
- [Supabase Row Level Security](https://supabase.com/docs/guides/database/postgres/row-level-security)
- [American Bible Society: RVR60](https://www.americanbible.org/rights-and-permissions/)
- [Biblica: permisos](https://www.biblica.com/permissions/)
- [Tyndale: permisos](https://www.tyndale.com/permissions)
