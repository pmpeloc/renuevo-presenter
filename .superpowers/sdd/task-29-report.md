# Task 29 — reducir la demora al empezar a reproducir un video (calentamiento de MediaPlayer)

Fecha: 2026-07-28

Rama: `main` (repositorio principal, sin worktree — fix puntual acordado con el usuario tras probar 3A+3B manualmente).

## Contexto

El usuario probó 3A+3B manualmente (import, reproducción desde biblioteca, cambio de perfil, etc.) y confirmó que funciona correctamente, pero notó ~1 segundo de demora entre apretar "Reproducir" y que el video efectivamente arranque. Pidió primero medir y analizar en profundidad antes de tocar código.

## Medición (antes de implementar)

Armé un arnés standalone (`MediaPlayer.Open()`→`MediaOpened`, igual que `BackgroundSlot.OpenAsync`) contra el máster real del usuario (5.9 Mbps, 1920×1080, 30 fps — el mismo que generó su prueba manual). Resultados:

| Escenario | Total (Open → primer frame visible) |
|---|---|
| Primer video de un proceso recién iniciado (3 corridas independientes) | 654 / 729 / 1008 ms |
| Segundo video en adelante (mismo proceso, mismo archivo o distinto, cualquier tamaño/bitrate) | 420-494 ms |
| Abrir un archivo **inexistente** primero, después el máster real | El máster real seguía tardando 635-865 ms — **NO calienta el pipeline** (falla demasiado rápido, antes de resolver un decoder real) |
| Abrir un archivo real chico (750KB) primero, después el máster real de 22MB | Calentamiento: 697 ms (en frío) → máster real: **494 ms** (ya tibio) |

Conclusión de la medición: el ~1 segundo percibido es casi enteramente el costo de inicialización de Media Foundation la primera vez que se abre CUALQUIER video en el proceso — no depende del archivo, tamaño ni bitrate (probé con el máster bueno de 22MB y uno viejo de 750KB, tiempos "tibios" casi iguales). Ese costo es de una sola vez por proceso, no por archivo: calentar con un archivo cualquiera acelera la apertura de un archivo completamente distinto después. Un archivo inexistente NO sirve para calentar (falla antes de tocar el decoder real).

Quedó un piso de ~400-500ms por cada apertura de un archivo nuevo, incluso "tibio" — no se reduce más con calentamiento; es el costo real de Media Foundation resolviendo el topology/decoder de cada archivo. Ese piso es la Opción B que quedó documentada como pendiente (precargar al seleccionar en la lista, no al apretar "Reproducir"), condicionada a la prueba física N3060 antes de decidir si vale la complejidad/recursos extra en el equipo mínimo.

## Decisión

Usuario aprobó implementar la Opción A: calentar el pipeline de `MediaPlayer` al abrir la salida pública, usando cualquier medio ya normalizado que exista en la biblioteca (sin necesitar empaquetar ni generar ningún archivo de video descartable — se confirmó que un archivo inexistente no sirve, así que se usa un `master_path` real ya existente).

## Cambio

Dos archivos de producción:

1. **`src/Renuevo.Presenter/Media/BackgroundPlayer.cs`** — nuevo método `public static async Task WarmUpAsync(Uri source)`: abre y cierra un `MediaPlayer` descartable e independiente de los slots activo/inactivo existentes (no toca `_active`/`_inactive`/el semáforo `_operationGate`). Nunca lanza excepción (falla silenciosa vía `MediaFailed`, y un `catch` general adicional) — es best-effort por diseño, una falla de calentamiento no debe afectar nada más.
2. **`src/Renuevo.Presenter/MainWindow.xaml.cs`** — nuevo método privado `WarmUpBackgroundPlayer()`, llamado al final de `OpenPublicOutput` (después de que la salida ya se abrió con éxito): busca el primer medio en `_mediaLibrary.List()` que tenga `MasterPath` no nulo y llama `BackgroundPlayer.WarmUpAsync(...)` sin esperarlo (`_ = ...`, fire-and-forget) para no bloquear la apertura de la salida. Si no hay ningún medio normalizado todavía (instalación nueva, cero imports), no hace nada — el primer video de esa instalación seguirá pagando el costo frío una vez, hasta que exista al menos un máster.

No se tocó `StageOutputWindow` (confirmado que no tiene `BackgroundPlayer`, no reproduce video).

## TDD — nota sobre cobertura automatizada

`BackgroundPlayer`/`BackgroundSlot` no tienen ningún test automatizado en este repo (confirmado: `TransitionFrame`, que es lógica pura, sí tiene tests; el resto de la clase, que depende de un `MediaPlayer` real en un hilo STA con `Dispatcher`, no). Es el mismo motivo por el que `PlayAsync`/`TransitionToAsync`, mucho más complejos que este método nuevo, tampoco tienen cobertura automatizada — se verifican manualmente. Seguí el mismo precedente para `WarmUpAsync` en vez de introducir infraestructura de test STA/`Dispatcher` nueva para un solo método, que hubiera sido agregar una capa de test nueva sin necesidad demostrada.

## Verificación

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 102, Omitido: 0, Total: 102, Duración: 4 s
```

**Verificación adicional del método real (no una reimplementación):** referencié el `Renuevo.Presenter.dll` ya compilado desde el arnés de medición y llamé directamente a `BackgroundPlayer.WarmUpAsync` (el método shippeado), en 3 procesos frescos independientes:

```
run 1: WarmUpAsync completó en 675 ms (calentamiento, en frío) → apertura real del máster: 502 ms
run 2: WarmUpAsync completó en 864 ms (calentamiento, en frío) → apertura real del máster: 601 ms
run 3: WarmUpAsync completó en 839 ms (calentamiento, en frío) → apertura real del máster: 461 ms
```

Confirmado: con el fix, la primera apertura real de un video después de abrir la salida pública queda en el rango "tibio" (461-601ms) en vez del rango "frío" (654-1008ms) — el calentamiento en sí ocurre en segundo plano al abrir la salida, sin bloquear `OnOpenOutputs`/`OpenPublicOutput`, así que no agrega demora visible a esa acción. Mejor caso: mejora perceptible; peor caso (calentamiento no terminó a tiempo, o cero medios importados aún): igual que antes, nunca peor.

```
git diff --check
  → exit code 0 (limpio)

git status --short (antes del commit)
  →  M src/Renuevo.Presenter/MainWindow.xaml.cs
     M src/Renuevo.Presenter/Media/BackgroundPlayer.cs
```

No se probó manualmente en la GUI real (entorno no interactivo, sin capacidad de manejar displays/diálogos) — la mejora está confirmada contra el método shippeado real, no simulada, pero la percepción subjetiva final ("¿se siente instantáneo ahora?") queda pendiente de que el usuario la confirme con la app corriendo.

## Fuera de alcance de esta sesión

- **Opción B** (precargar al seleccionar en la lista, ataca el piso de ~400-500ms que queda incluso "tibio") — documentada, no implementada, condicionada a decidir después de la prueba física N3060 si vale la complejidad/recursos extra en el equipo mínimo.
- Ningún cambio a `BackgroundSlot`, `TransitionFrame`, `PresentationSession`, ni a la arquitectura de dos slots activo/inactivo.

## Commit

Local únicamente, sin `push`:

```
fix: warm up the background MediaPlayer pipeline when a public output opens
```

(hash exacto confirmado después del commit, ver `git log`)
