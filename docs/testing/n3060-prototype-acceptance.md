# Protocolo de aceptación física — prototipo N3060

Fecha: __________  Operador: __________  Build/commit: __________

## Precondiciones bloqueantes

| Precondición obligatoria | Valor observado | Cumple |
| --- | --- | --- |
| CPU Intel Celeron N3060 | | [ ] Sí [ ] No |
| 4 GB de RAM instalada | | [ ] Sí [ ] No |
| Windows 11 | | [ ] Sí [ ] No |
| Tres pantallas extendidas y distintas: operador, público y escenario | | [ ] Sí [ ] No |
| Público 1920×1080 por HDMI integrado | | [ ] Sí [ ] No |
| Escenario por USB-HDMI | | [ ] Sí [ ] No |
| Al menos dos pantallas con escalas DPI distintas | | [ ] Sí [ ] No |
| Una salida ubicada con coordenada X o Y negativa | | [ ] Sí [ ] No |
| Dispositivo de audio predeterminado de Windows identificado y audible | | [ ] Sí [ ] No |
| Fondo A y Fondo B con video H.264 720p/30 y audio AAC | | [ ] Sí [ ] No |

Si una precondición no coincide o queda sin verificar, este protocolo no puede marcarse **APROBADO**.

## Equipo y material

| Dato | Valor |
| --- | --- |
| CPU | |
| RAM instalada | |
| Versión y compilación de Windows | |
| GPU | |
| Versión del driver de video | |
| Adaptador USB-HDMI (marca/modelo/chipset) | |
| Pantalla operador (modelo/resolución/Hz/escala DPI/bounds X,Y,W,H) | |
| Pantalla pública (modelo/resolución/Hz/escala DPI/bounds X,Y,W,H) | |
| Pantalla escenario (modelo/resolución/Hz/escala DPI/bounds X,Y,W,H) | |
| Dispositivo de audio predeterminado de Windows | |
| Fondo A (identificador y ruta completa) | |
| Fondo A (video codec/resolución/fps/duración/bitrate; audio codec/canales/Hz) | |
| Fondo B (identificador y ruta completa) | |
| Fondo B (video codec/resolución/fps/duración/bitrate; audio codec/canales/Hz) | |

Fondo A y Fondo B deben ser MP4 distintos H.264, 1280×720, 30 fps, ambos con audio AAC estéreo a 48 kHz. No iniciar FFmpeg ni otra conversión durante la prueba.

## Preparación de pantallas

1. Conectar la salida pública al HDMI integrado y escenario al adaptador USB-HDMI.
2. En **Configuración > Sistema > Pantalla**, elegir **Extender estas pantallas**; no duplicar.
3. Marcar la pantalla del operador como principal y confirmar resolución/frecuencia de las tres.
4. Configurar al menos dos escalas DPI distintas y ubicar una salida a la izquierda o arriba de la principal para obtener X o Y negativa. Registrar escalas y bounds físicos en la tabla anterior.
5. Elegir y registrar el dispositivo de audio predeterminado de Windows; reproducir un sonido del sistema para confirmar que es audible.
6. Abrir Renuevo Presenter. Asignar **Pantalla pública** al HDMI integrado y **Pantalla de escenario** al USB-HDMI.
7. Abrir las salidas y comprobar visualmente que ninguna aparece sobre el operador.
8. Con las salidas abiertas, cambiar una escala DPI o bounds y volver al valor de prueba. Confirmar que cada salida se recoloca en el mismo `DeviceName` y nunca migra a otra pantalla.
9. Seleccionar **Fondo A**, dejar **Suave** desmarcado (modo compatible), mute activado y volumen en 100.
10. Desactivar mute durante al menos 60 segundos y confirmar audio por el dispositivo predeterminado. Mantener audio desmuteado para las comprobaciones de blackout y transición.
11. Abrir Administrador de tareas para leer CPU del proceso y confirmar que no existe un proceso FFmpeg.
12. Guardar evidencia de **Suave apagado**: captura/ruta ________________________________.

El modo compatible debe mantener un solo decodificador de video activo. Registrar cómo se verificó durante cambios Fondo A ↔ Fondo B:

- [ ] Observado con herramienta/procedimiento: ______________________________________
- [ ] PENDIENTE: la herramienta usada no expone cantidad de decodificadores.

Administrador de tareas permite registrar proceso, CPU y motor `Video Decode`, pero no demuestra por sí solo cuántas instancias de decodificador mantiene WPF. Si no hay evidencia directa, dejar **PENDIENTE** y no aprobar este criterio.

## Evidencia bloqueante de DPI y topología

| Comprobación obligatoria | Resultado/evidencia |
| --- | --- |
| Tres `DeviceName` distintos y operador como principal | |
| Al menos dos escalas DPI distintas, con valores registrados | |
| Una salida con X o Y negativa, con bounds registrados | |
| Cambio de escala/bounds recoloca público en su mismo `DeviceName` | |
| Cambio de escala/bounds recoloca escenario en su mismo `DeviceName` | |
| Reconectar escenario, reseleccionar su mismo `DeviceName` y pulsar **Abrir salidas** restaura letra actual, siguiente y reloj sin interrumpir video/audio público | |

Una fila vacía o no verificable bloquea **APROBADO**.

## Qué significan las métricas

- `RAM` es `WorkingSet64` del proceso, muestreado una vez por segundo.
- `UI fps` cuenta eventos WPF `CompositionTarget.Rendering` durante el último segundo. Es una aproximación de actividad de composición, no FPS físicos ni prueba de scan-out.
- `cambio UI WPF` mide desde una navegación efectiva hasta el próximo evento global WPF `CompositionTarget.Rendering`. Es una sola latencia del dispatcher/compositor WPF; no representa público ni escenario por separado y no mide GPU, cable, adaptador, refresco ni scan-out físico.
- `pausa UI máx.` es el mayor retraso observado por un `DispatcherTimer` de 100 ms desde el inicio de la aplicación.
- `inicio` va desde `App.OnStartup` hasta `MainWindow.ContentRendered`.

Usar **Copiar** para conservar la línea de métricas. Registrar CPU por separado desde Administrador de tareas.

El objetivo menor a 100 ms se verifica por cada salida con medición física externa (por ejemplo, video de alta velocidad con referencia simultánea al comando del operador). La métrica WPF no reemplaza esa evidencia.

Método físico usado: ____________________________________________________________

Evidencia público <100 ms (archivo/timecode/resultado): __________________________

Evidencia escenario <100 ms (archivo/timecode/resultado): ________________________

## Evidencia bloqueante de audio

Ejecutar estas comprobaciones con audio desmuteado y un tramo identificable del MP4. Para posición, usar un frame/timecode visible o una referencia audiovisual equivalente.

| Comprobación obligatoria | Resultado/evidencia |
| --- | --- |
| Fondo A y Fondo B reportan audio AAC y se oyen por el dispositivo predeterminado | |
| Se reprodujo al menos un tramo desmuteado de 60 s | |
| Blackout produce silencio total durante 10 s | |
| La posición queda pausada durante blackout | |
| Al salir de blackout se restaura la misma posición y el volumen previo | |
| En compatible, el audio baja y sube junto con el fundido visual A ↔ B | |

Una fila vacía o no verificable bloquea **APROBADO**. El cruce audiovisual suave se registra aparte y sigue siendo opcional en el N3060.

## Prueba inicial — 15 minutos

1. Iniciar la aplicación y anotar el tiempo de inicio mostrado.
2. Reproducir Fondo A en modo compatible durante 15 minutos.
3. Cada cinco minutos ejecutar, en este orden: siguiente, anterior, confirmar audio desmuteado, anotar posición/volumen, blackout diez segundos y volver, verificar posición/volumen restaurados, cambiar volumen, Fondo A → Fondo B en compatible y Fondo B → Fondo A en compatible.
4. En el minuto 10, desconectar sólo escenario durante 30 segundos. Al reconectarlo, reseleccionar exactamente el mismo `DeviceName` en **Pantalla de escenario** y pulsar **Abrir salidas**. Confirmar letra actual, letra siguiente y reloj `HH:mm` en escenario, mientras video y audio público continúan sin corte durante todo el procedimiento.
5. Registrar minutos 0 y 15 en la tabla. Si algún criterio obligatorio falla, detener, corregir y repetir antes de la prueba final.

| Minuto | RAM MB | CPU % | UI fps aprox. | Cambio UI WPF ms | Pausa UI máx. ms | Público 720p/30 estable | Audio/blackout correcto | Un decodificador | Observaciones |
| ---: | ---: | ---: | ---: | ---: | ---: | --- | --- | --- | --- |
| 0 | | | | | | | | | |
| 15 | | | | | | | | | |

Observaciones prueba inicial:

________________________________________________________________________________

## Prueba final — 2 horas, modo compatible

1. Reiniciar aplicación y Administrador de tareas; iniciar Fondo A H.264 720p/30 con **Suave apagado**.
2. Durante 120 minutos, cada cinco minutos ejecutar: siguiente, anterior, confirmar audio desmuteado, anotar posición/volumen, blackout diez segundos y volver, verificar posición/volumen restaurados, cambiar volumen, Fondo A → Fondo B en compatible y Fondo B → Fondo A en compatible.
3. Al menos una vez entre los minutos 30 y 90, desconectar escenario durante 30 segundos. Al reconectarlo, reseleccionar exactamente el mismo `DeviceName` en **Pantalla de escenario** y pulsar **Abrir salidas**. Confirmar letra actual, letra siguiente y reloj `HH:mm` en escenario; no tocar público y confirmar continuidad de su video y audio durante todo el procedimiento.
4. En los minutos 0, 15, 30, 60, 90 y 120 copiar métricas, anotar CPU y confirmar visualmente continuidad de público.
5. Confirmar durante toda la sesión que no aparece ningún proceso FFmpeg.

| Minuto | RAM MB | CPU % | UI fps aprox. | Cambio UI WPF ms | Pausa UI máx. ms | Público 720p/30 estable | Audio/blackout correcto | FFmpeg ausente | Observaciones |
| ---: | ---: | ---: | ---: | ---: | ---: | --- | --- | --- | --- |
| 0 | | | | | | | | | |
| 15 | | | | | | | | | |
| 30 | | | | | | | | | |
| 60 | | | | | | | | | |
| 90 | | | | | | | | | |
| 120 | | | | | | | | | |

Inicio: ________ ms

## Criterios obligatorios — modo compatible

| Criterio | Resultado/evidencia |
| --- | --- |
| Inicio menor a 5 s | |
| Cambio UI WPF registrado sin atribuirlo a una salida | |
| Cambio público menor a 100 ms con evidencia física | |
| Cambio escenario menor a 100 ms con evidencia física | |
| Proceso menor a 350 MB | |
| Sin crecimiento continuo de memoria durante dos horas | |
| Sin congelamiento del operador, público o escenario | |
| Cero procesos FFmpeg mientras las salidas están activas | |
| Evidencia de Suave apagado durante toda la prueba | |
| Un solo decodificador activo en cambios Fondo A ↔ Fondo B | |
| Público H.264 720p/30 estable durante dos horas | |
| Reseleccionar el mismo `DeviceName` y abrir escenario restaura actual/siguiente/reloj sin afectar video/audio público | |
| Evidencia DPI/topología completa, incluida coordenada negativa | |
| Evidencia de audio completa: AAC, desmute, blackout, posición, volumen y fundido compatible | |

Una celda obligatoria vacía o no verificable impide marcar **APROBADO**.

Resultado modo compatible (marcar uno sólo después de ejecutar): [ ] APROBADO  [ ] RECHAZADO

Motivo/evidencia: _______________________________________________________________

## Prueba separada opcional — modo suave

No mezclar este resultado con la aceptación obligatoria del modo compatible.

1. Reiniciar la aplicación, seleccionar el mismo equipo y Fondo A, y activar **Suave**.
2. Ejecutar durante ________ minutos cambios Fondo A ↔ Fondo B con audio desmuteado, navegación, blackout y volumen cada cinco minutos.
3. Confirmar si opacidades y volúmenes forman un cruce audiovisual continuo; registrar cortes, chasquidos o desincronización.
4. Registrar degradación visual, solapamiento, RAM, CPU, UI fps y pausa máxima.

| Duración | RAM máx. MB | CPU máx. % | UI fps mín. aprox. | Pausa UI máx. ms | Cruce audiovisual | Observaciones |
| --- | ---: | ---: | ---: | ---: | --- | --- |
| | | | | | | |

Resultado modo suave (marcar uno sólo después de ejecutar): [ ] APROBADO  [ ] RECHAZADO

Motivo/evidencia: _______________________________________________________________
