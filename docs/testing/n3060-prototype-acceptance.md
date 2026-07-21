# Protocolo de aceptación física — prototipo N3060

Fecha: __________  Operador: __________  Build/commit: __________

## Equipo y material

| Dato | Valor |
| --- | --- |
| CPU | |
| RAM instalada | |
| Versión y compilación de Windows | |
| GPU | |
| Versión del driver de video | |
| Adaptador USB-HDMI (marca/modelo/chipset) | |
| Pantalla pública (modelo/resolución/Hz) | |
| Pantalla de escenario (modelo/resolución/Hz) | |
| Archivo de video (nombre) | |
| Video (codec/resolución/fps/duración/bitrate) | |

El video obligatorio es H.264, 1280×720, 30 fps. No iniciar FFmpeg ni otra conversión durante la prueba.

## Preparación de pantallas

1. Conectar la salida pública al HDMI integrado y escenario al adaptador USB-HDMI.
2. En **Configuración > Sistema > Pantalla**, elegir **Extender estas pantallas**; no duplicar.
3. Marcar la pantalla del operador como principal y confirmar resolución/frecuencia de las tres.
4. Abrir Renuevo Presenter. Asignar **Pantalla pública** al HDMI integrado y **Pantalla de escenario** al USB-HDMI.
5. Abrir las salidas y comprobar visualmente que ninguna aparece sobre el operador.
6. Seleccionar el MP4, dejar **Suave** desmarcado (modo compatible), mute activado y volumen en 100.
7. Abrir Administrador de tareas para leer CPU del proceso y confirmar que no existe un proceso FFmpeg.

## Qué significan las métricas

- `RAM` es `WorkingSet64` del proceso, muestreado una vez por segundo.
- `UI fps` cuenta eventos WPF `CompositionTarget.Rendering` durante el último segundo. Es una aproximación de actividad de composición, no FPS físicos ni prueba de scan-out.
- `cambio público` y `escenario` miden desde el comando hasta que el Dispatcher de cada salida alcanza prioridad `Render`. No miden entrega de GPU, cable, adaptador ni refresco físico; la observación visual sigue siendo obligatoria.
- `pausa UI máx.` es el mayor retraso observado por un `DispatcherTimer` de 100 ms desde el inicio de la aplicación.
- `inicio` va desde `App.OnStartup` hasta `MainWindow.ContentRendered`.

Usar **Copiar** para conservar la línea de métricas. Registrar CPU por separado desde Administrador de tareas.

## Prueba inicial — 15 minutos

1. Iniciar la aplicación y anotar el tiempo de inicio mostrado.
2. Reproducir el video en modo compatible durante 15 minutos.
3. Cada cinco minutos ejecutar, en este orden: siguiente, anterior, blackout diez segundos y volver, cambiar volumen, elegir otro fondo compatible y volver al original.
4. En el minuto 10, desconectar y reconectar sólo el escenario; confirmar que público y video continúan.
5. Registrar minutos 0 y 15 en la tabla. Si algún criterio obligatorio falla, detener, corregir y repetir antes de la prueba final.

Observaciones prueba inicial:

________________________________________________________________________________

## Prueba final — 2 horas, modo compatible

1. Reiniciar aplicación y Administrador de tareas; iniciar video H.264 720p/30 en modo compatible.
2. Durante 120 minutos, cada cinco minutos ejecutar: siguiente, anterior, blackout diez segundos y volver, cambiar volumen, cambiar a otro fondo compatible y volver al original.
3. Al menos una vez entre los minutos 30 y 90, desconectar escenario durante 30 segundos y reconectarlo. No tocar público.
4. En los minutos 0, 15, 30, 60, 90 y 120 copiar métricas, anotar CPU y confirmar visualmente continuidad de público.
5. Confirmar durante toda la sesión que no aparece ningún proceso FFmpeg.

| Minuto | RAM MB | CPU % | UI fps aprox. | Cambio público ms | Escenario ms | Pausa UI máx. ms | Público 720p/30 estable | FFmpeg ausente | Observaciones |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- | --- |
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
| Cambios público y escenario menores a 100 ms | |
| Proceso menor a 350 MB | |
| Sin crecimiento continuo de memoria durante dos horas | |
| Sin congelamiento del operador, público o escenario | |
| Cero procesos FFmpeg mientras las salidas están activas | |
| Público H.264 720p/30 estable durante dos horas | |
| Reconectar escenario no afecta público | |

Resultado modo compatible (marcar uno sólo después de ejecutar): [ ] APROBADO  [ ] RECHAZADO

Motivo/evidencia: _______________________________________________________________

## Prueba separada opcional — modo suave

No mezclar este resultado con la aceptación obligatoria del modo compatible.

1. Reiniciar la aplicación, seleccionar el mismo equipo y video, y activar **Suave**.
2. Ejecutar durante ________ minutos cambios de fondo, navegación, blackout y volumen cada cinco minutos.
3. Registrar degradación visual, solapamiento, RAM, CPU, UI fps y pausa máxima.

| Duración | RAM máx. MB | CPU máx. % | UI fps mín. aprox. | Pausa UI máx. ms | Observaciones |
| --- | ---: | ---: | ---: | ---: | --- |
| | | | | | |

Resultado modo suave (marcar uno sólo después de ejecutar): [ ] APROBADO  [ ] RECHAZADO

Motivo/evidencia: _______________________________________________________________
