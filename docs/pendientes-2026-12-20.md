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

## Tirones — ARREGLADO en la compu de desarrollo, falta confirmarlo donde pasaba

El dueño aclaró (2026-12-26) que era la app tildada unos 2 segundos al cambiar de fondo o de
diapositiva. Causa y medición en `progress.md`. Si vuelve a pasar, mirar primero
`scripts/telemetria.ps1`: dice en qué compu, cuándo y con qué carga.

## Entrega 2 — HECHA (2026-12-26, v0.1.54)

Botón Opciones, orden, alcance, etiquetas y clic derecho. Detalle en `progress.md`.

## Entrega 3 — PENDIENTE (es lo que sigue)

- **Hecho en la v0.1.56**: fondo propio de cada canción, desde el editor. Falta el general.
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
