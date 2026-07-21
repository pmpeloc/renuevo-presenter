# Task 6 report: video continuo y fundidos nativos

## Status

Implementado con BCL/WPF: dos `MediaPlayer` y dos `VideoDrawing` persistentes por salida pública, sin FFmpeg, paquetes, persistencia, logging, MVVM, servicio ni interfaz nuevos.

## TDD de `TransitionFrame`

- RED: `dotnet test --no-restore --filter FullyQualifiedName~TransitionFrameTests --disable-build-servers -m:1 -nodeReuse:false` falló con `CS0234` porque `Renuevo.Presenter.Media` todavía no existía.
- GREEN: el mismo comando pasó 5/5 después de agregar `TransitionFrame.Smooth` y `BackgroundTransitionMode`.
- La prueba cubre progreso menor que cero, extremos, punto medio y progreso mayor que uno; opacidad y volumen se cruzan con el mismo valor clampado.

## Estados, cancelación y lifecycle

- `BackgroundSlot` crea una sola vez su player, drawing y brush. `OpenAsync` completa solo con `MediaOpened`, propaga `MediaFailed` y elimina ambos handlers temporales en `finally`; cancelación o fallo también detienen y cierran el slot.
- `MediaEnded` vuelve a `TimeSpan.Zero` y reproduce; `Dispose` desuscribe ese loop, detiene y cierra el player.
- `BackgroundPlayer` posee exactamente dos slots y serializa cambios con `SemaphoreSlim`, sin bloquear el Dispatcher. El loop usa `Stopwatch` y esperas cancelables de 1–16 ms; no usa `Thread.Sleep`.
- Compatible desvanece el activo durante media duración, lo detiene/cierra y recién entonces abre el siguiente; nunca reproduce dos decodificadores simultáneamente. Si se cancela antes del cierre restaura el activo; si se cancela/falla después, cierra el nuevo parcial y queda negro, con cero slots activos.
- Suave abre el inactivo con volumen/opacidad cero, reproduce ambos durante 400 ms, cruza opacidad/volumen con `TransitionFrame` y después cierra el anterior. Al cancelar/fallar cierra el nuevo y restaura el anterior.
- En todos los fallos/cancelaciones quedan como máximo un slot abierto/reproduciendo y el otro detenido. Cerrar la ventana cancela operaciones pendientes antes de liberar ambos players.
- Blackout llama primero `Pause`, conserva la posición, fuerza volumen efectivo cero y recién muestra negro; al salir oculta negro, reanuda desde la posición actual y restaura mute/volumen. No modifica la sesión ni el escenario.

## Integración

- `PublicOutputWindow` crea un solo `BackgroundPlayer` después de inicializar sus dos capas y lo dispone al cerrar.
- Solo `Elegir MP4…` llama `PlayAsync` o `TransitionToAsync`; cambios de `Current` continúan limitados a bindings de texto y nunca llaman multimedia.
- El operador ofrece MP4, Compatible/Suave (compatible por defecto), mute activado por defecto y volumen 0–100. `MediaPlayer` conserva la salida de audio predeterminada de Windows.
- La auto-revisión detectó y corrigió el cierre directo de la salida durante `MediaOpened`: el handler `Closed` cancela también el token del operador y evita un error espurio.

## Verificación automatizada

- Test focal: 5/5 correctas.
- Suite completa: 18/18 correctas con `dotnet test --no-restore --disable-build-servers -m:1 -nodeReuse:false`.
- Build: correcto, 0 warnings y 0 errores con `dotnet build --no-restore --disable-build-servers -m:1 -nodeReuse:false`.
- `git diff --cached --check`: correcto.
- Revisión estática: un único sitio `new MediaPlayer()` en el constructor de slot, instanciado por los dos slots persistentes; no hay `Thread.Sleep`, paquetes nuevos ni llamadas de `Current` al video.

## Prueba manual pendiente

No existe un `.mp4` fixture en el repositorio/worktree. Por esa razón no se ejecutó ni simuló `dotnet run` para afirmar continuidad de cinco minutos, reanudación tras diez segundos, ausencia de solape en Administrador de tareas ni cruce audiovisual de 400 ms. Los cuatro pasos del brief quedan pendientes con un H.264 1280×720/30 real.

## Concerns

- Falta la aceptación manual con codec, dispositivo de audio y hardware Windows reales; build y revisión no validan comportamiento del decoder.
- En Compatible, una cancelación/falla ocurrida después de cerrar el anterior prioriza la regla de no solapar decodificadores y puede dejar la salida negra hasta elegir otro fondo.
