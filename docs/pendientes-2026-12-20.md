# Pedidos del dueño del 2026-12-20: estado y lo que falta

Pedido original (resumen fiel): botón «Opciones» al lado de «+ Agregar» en el panel
de medios con orden (fecha de creación, más usados primero, varios); mientras está
abierto la hora desaparece hasta «Aplicar cambios» (botón al final); un cuadro para
elegir si la configuración vale para videos e imágenes, solo videos o solo imágenes;
un video de fondo predeterminado para canciones con ventana de vista previa;
etiquetas para los videos («rápidos», «lentos»); un fondo exclusivo para la Biblia
que queda hasta que se cambie; tirones; PowerPoint fuera de OBS «sin fondo»; Esc
cierra Ajustes y las ventanas de letras; clic derecho en videos o imágenes para
ordenarlos en carpetas; HDMI detectado con la app abierta (y al desconectar, una
ventana chica cerrable en vez de quedar tapando todo); Pausa y ralentizar al lado
de Loop; el loop no debe verse negro (cortar 1 s antes del final).

## Entrega 1 — HECHA (v0.1.47, commit 761f900)

Loop sin negro, Pausa y velocidad, OBS sin fondo sin PowerPoint/HTML, Esc, HDMI en
caliente. Detalle en `progress.md`. Falta probar HDMI con un proyector real.

## Tirones — ABIERTO

Medido con Playwright (CPU 4x y 6x, video 1080p, operador abierto, 60 cambios de
diapositiva): 0 cuadros perdidos, una sola tarea larga de ~200 ms al cargar. No se
reproduce fuera de la compu real. Script de medición: se puede rearmar con
`Emulation.setCPUThrottlingRate`, un rAF que registra huecos > 50 ms, un
PerformanceObserver de `longtask` y `video.getVideoPlaybackQuality()`.

Preguntado al dueño (sin respuesta aún):
1. ¿En qué compu pasa (netbook u otra)?
2. ¿Mejora apagando la vista previa animada del operador (pref
   `renuevo-animated-preview`, prendida por defecto)?

Sospechas: el mismo video se decodifica dos veces (vista previa animada + proyector,
tres con OBS abierto), o la GPU. Si se confirma la primera: vista previa animada
apagada por defecto en compus chicas, o una copia de baja resolución para la vista
previa.

## Entrega 2 — PENDIENTE (sigue después de la 1, ~4 h)

Panel de medios (`src/ui/src/MediaPanel.tsx`):
- Botón «Opciones» al lado de «+ Agregar». Al abrirlo, el panel de Opciones ocupa la
  columna de la HORA (derecha); la hora vuelve al tocar «Aplicar cambios» (último
  botón). Nada se aplica hasta «Aplicar cambios».
- Orden: más nuevos, más viejos (fecha de creación), más usados primero (contar usos
  al poner un fondo: requiere guardar un contador por medio en el host) y nombre A-Z.
- Alcance: videos e imágenes / solo videos / solo imágenes (a qué pestaña se aplica
  el orden elegido).
- Etiquetas por video/imagen (ej. «rápido», «lento»), visibles en la miniatura y
  filtrables.
- Clic derecho en una miniatura → «Mover a carpeta…» con la lista de carpetas; al
  aceptar queda en esa carpeta. (Decisión tomada sin respuesta del dueño: mover a
  carpeta, no agrupar automático por etiqueta.)

## Entrega 3 — PENDIENTE (sigue después de la 2, ~3 h)

- Fondo predeterminado para canciones, con ventana de vista previa para ver cómo
  queda. Decisión tomada: uno general y cada canción puede tener el suyo, que manda;
  al poner una canción en vivo se pone ese fondo.
- Fondo fijo para la Biblia: al poner un versículo se usa siempre ese fondo hasta
  que el dueño lo cambie; al volver a una canción se pone el de la canción (o el que
  había antes si no tiene). Respetar la regla de snapshot de `CLAUDE.md`.

## Notas para retomar

- `WebWindowTests.PlaceOutput_NeverTakesTheKeyboardFromTheOperator` falla también
  en el commit anterior a la Entrega 1 (foco de Windows en la sesión): revisar
  aparte, no es de estos cambios.
- `VideoPaused` viaja en DisplaySettings: se guarda y se sincroniza como VideoLoop.
  Si molesta que una pausa sobreviva al reinicio, sacarla de la persistencia.
- npm no está en el PATH de las sesiones: `C:\Users\pmpel\AppData\Local\nvm\v24.22.1`.
