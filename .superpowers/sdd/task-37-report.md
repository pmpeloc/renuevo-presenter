# Task 37 — espejo en vivo renderizado + grilla de diapositivas por sección

Fecha: 2026-07-29/30

Rama: `main` (repositorio principal). Implementado en worktree `.worktrees/live-mirror-and-slide-grid` (rama `live-mirror-and-slide-grid`), mergeado localmente a `main` (fast-forward) al cerrar la etapa. Worktree y rama eliminados tras el merge.

Depende de: `docs/superpowers/specs/2026-07-30-live-mirror-and-slide-grid-design.md`, `docs/superpowers/plans/2026-07-30-live-mirror-and-slide-grid.md` (las 6 tasks). Sigue a [task-34-report.md](task-34-report.md) (Task 33/34 dejaron esto explícitamente fuera de alcance).

## Contexto

Reemplazar el panel "Actual/Siguiente" de texto plano de `MainWindow` por (1) un espejo en vivo renderizado (con video en movimiento real) de las salidas PÚBLICO y ESCENARIO, reutilizando el mismo `MediaPlayer` que ya administra `BackgroundPlayer` — sin segundo decodificador — y (2) una grilla de diapositivas del ítem cargado, agrupada por sección (Verso/Coro/Puente), con resaltado EN VIVO/Siguiente y navegación por click.

Ejecutado con `superpowers:subagent-driven-development`: worktree aislado, un implementador fresco por task, revisión de task (spec + calidad) después de cada una, revisión final de rama completa al terminar las 6 tasks.

## Cambios por task

### Task 1 — exponer brushes y opacidad de `BackgroundPlayer`

`Media/BackgroundPlayer.cs`: propiedades públicas de sólo lectura `LayerABrush`/`LayerBBrush` (los `DrawingBrush` ya existentes de `_slotA`/`_slotB`) y dos eventos `LayerAOpacityChanged`/`LayerBOpacityChanged` (`EventHandler<double>`), disparados desde el único punto ya existente que muta opacidad (`SetOpacity`) — cubre los 5 call sites reales (`PlayCoreAsync`, las dos transiciones, `SwapSlots`, `OnSlotPlaybackFailed`) sin tocarlos individualmente. `BackgroundPlayer` sigue sin conocer los `Rectangle` del mirror. Sin test nuevo (reenvío puro de valores ya calculados, sin lógica de decisión nueva — confirmado en la revisión de task).

### Task 2 — `PresentationSession.MoveTo(index)`

Mismo patrón que `MoveNext`/`MovePrevious`: valida rango sin lanzar, actualiza `_slideIndex`, notifica `Current`/`Next`, devuelve `bool`. TDD: RED real `CS1061` (3 call sites del test), GREEN con 2 tests (`MoveToJumpsDirectlyToGivenIndexAndNotifiesCurrentAndNext`, `MoveToIgnoresOutOfRangeIndex`, éste último cubre ambos límites: negativo y `== Count`).

### Task 3 — agrupación por sección en `PresentationSnapshotBuilder`

Tipo nuevo `Library/SlideGridSection.cs` (`SlideGridCard(int AbsoluteIndex, SlideSnapshot Slide)`, `SlideGridSection(string? Key, string? Label, IReadOnlyList<SlideGridCard> Cards)`). Dos overloads nuevos `BuildSlideGrid(SongRecord)`/`BuildSlideGrid(BibleVerseRecord)` — **sin tocar `FromSong`/`FromVerse`** (los 4 call sites reales en `MainWindow.xaml.cs` dependían de su firma exacta). `BuildSlideGrid(SongRecord)` agrupa por `Key` en orden de primera aparición en `Sequence`; una sección repetida agrega tarjetas a la misma sección en vez de duplicarla. `BuildSlideGrid(BibleVerseRecord)` reutiliza `FromVerse` internamente (no reimplementa `Fits`/`SplitNearCenter`) y sintetiza una única sección con `Label = null` (señal de "sin tabs"). TDD: RED real `CS0117` (`BuildSlideGrid` no existía), GREEN con 2 tests cubriendo secciones repetidas (Verso-Coro-Verso-Coro, verificando índice absoluto contra `FromSong` real) y el caso versículo.

### Task 4 — espejos PÚBLICO EN VIVO + ESCENARIO en `MainWindow`

`MainWindow.xaml`/`.xaml.cs`: dos miniaturas 16:9 (`Viewbox` 224×126) lado a lado. El mirror de PÚBLICO usa `Rectangle`s (`MirrorPublicLayerA`/`B`) cuyo `Fill` se asigna a `_publicOutput.BackgroundPlayer.LayerABrush`/`LayerBBrush` (Task 1) al abrir la salida (`OpenPublicOutput`), con opacidad replicada vía los eventos nuevos — suscripción/desuscripción simétrica con `OnPublicOutputClosed` (mismo patrón ya usado para `PlaybackFailed`). Blackout/Limpiar texto/Limpiar fondo se reflejan vía una suscripción nueva a `_session.PropertyChanged` (de por vida de `MainWindow`, no atada a si la salida está abierta), con el mismo patrón code-behind que ya usa `PublicOutputWindow` (sin `IValueConverter` nuevo). El mirror de ESCENARIO no depende de que la salida física esté abierta (igual que la salida real, que nunca tuvo capa de video) — texto + reloj propio (`DispatcherTimer` nuevo). Sin `UserControl` compartido (duplicar el XAML de layout era más simple para este tamaño de cambio). Sin test automatizado (UI/`MediaPlayer` real).

### Task 5 — grilla de diapositivas en `MainWindow`

Campo `_loadedSections` poblado en los 4 call sites que ya llaman `_session.Load(...)`. Dos métodos separados para evitar un bug real de UX: `RebuildSlideGrid()` (reconstruye todo el árbol visual — `TabControl` si hay más de una sección, `WrapPanel` plano si hay 0 o 1 — llamado sólo tras `Load` y una vez en el constructor) vs. `UpdateSlideGridHighlight()` (sólo recolorea botones ya cacheados, conectado a los cambios de `Current`/`Next` vía el mismo switch de la Task 4) — si se reconstruyera el `TabControl` en cada navegación, la pestaña seleccionada se resetearía a la primera en medio de la canción. Click en una tarjeta llama `_session.MoveTo(card.AbsoluteIndex)`. Brushes nuevos `LiveBrush`/`NextBrush` en `Themes/DarkTheme.xaml`. Sin test automatizado (layout + interacción visual).

### Task 6 — reordenamiento final

El orden final (espejos → grilla → contenido preexistente) ya había quedado correcto desde la Task 5 — confirmado por revisión de código antes de tocar nada, sin cambios innecesarios. El trabajo real de esta task fue corregir un finding "minor" ya parkeado de la Task 4: el mirror de ESCENARIO tenía `Margin="64"` en el `Grid` interior de 1920×1080 (copiado de `StageOutputWindow.xaml`), lo que hacía que el `Viewbox` de 224×126 (16:9 exacto) escalara en realidad una caja de 2048×1208 (proporción ≈1.695), distorsionando el mirror. Se sacó el margen sin reemplazo.

## Revisión final de rama (whole-branch) — encontró un bug real cross-task

Tras las 6 tasks (cada una ya aprobada individualmente), la revisión final sobre el diff completo (`d3bc468..cd4b7a6`) encontró **un bug real de integración que ningún revisor por task pudo ver por sí solo**:

`UpdateSlideGridHighlight()` comparaba `ReferenceEquals(card.Slide, _session.Current)` — identidad de referencia del objeto `SlideSnapshot`. Esto se rompía en dos escenarios reales:
1. **Versículos bíblicos:** `BuildSlideGrid(BibleVerseRecord)` llama a `FromVerse(verse)` una segunda vez (aparte de la llamada que hace `_session.Load`), creando instancias `SlideSnapshot` nuevas — la comparación por referencia nunca daba `true`, así que ninguna tarjeta de versículo se resaltaba jamás.
2. **Canciones con sección repetida** (ej. Verso-Coro-Verso-Coro, el uso real de una canción): el mismo objeto `SlideSnapshot` aparece en más de una tarjeta — cuando `Current` era ese objeto, **todas** las tarjetas que lo referenciaban se resaltaban a la vez, no sólo la posición realmente activa.

**Arreglo de raíz** (no un parche del síntoma): se agregó `PresentationSession.CurrentIndex` (propiedad de sólo lectura, TDD con test `CurrentIndexTracksSlideIndexAcrossLoadAndNavigation`) y se cambió `UpdateSlideGridHighlight()` para comparar `card.AbsoluteIndex == _session.CurrentIndex` / `== _session.CurrentIndex + 1` — el índice absoluto ya existía en `SlideGridCard` justo para esto. Se corrigió también el párrafo de la sección 4 del diseño que afirmaba (incorrectamente, como demostró este bug) que exponer el índice "no hacía falta".

La misma ronda de fixes agrupó, por ser barato hacerlo en el mismo cambio: el mirror de PÚBLICO no reproducía los límites de texto de la salida real (`LineHeight`/`MaxHeight`/`TextTrimming` faltantes — una diapositiva de canción larga se recorta en la salida real pero se mostraba completa en el mirror), el margen del mirror de ESCENARIO reubicado a un `Grid` interior (para no volver a romper la proporción 16:9), código muerto (`HorizontalContentAlignment` sin efecto por el `ControlTemplate` de `Button`), y el cacheo de los brushes `LiveBrush`/`NextBrush`/`DividerBrush` (antes resueltos con `FindResource` en cada navegación).

Re-revisión acotada del fix: **todos los findings ADDRESSED, sin breakage nuevo**. Nota operativa: la primera invocación de la revisión final se cortó por un error de límite de gasto mensual de la API a mitad de tarea; se reanudó el mismo agente desde su transcript (sin perder el trabajo ya hecho) y completó normalmente.

## TDD — evidencia RED/GREEN real

| Task | Test | RED real |
|---|---|---|
| 2 | `MoveToJumpsDirectlyToGivenIndexAndNotifiesCurrentAndNext` / `MoveToIgnoresOutOfRangeIndex` | `CS1061` (`MoveTo` no existía, 3 ocurrencias) |
| 3 | `BuildSlideGridGroupsSlidesBySectionWithAbsoluteIndex` / `BuildSlideGridForVerseReturnsSingleUnlabeledSection` | `CS0117` (`BuildSlideGrid` no existía, 2 ubicaciones) |
| fix final | `CurrentIndexTracksSlideIndexAcrossLoadAndNavigation` | `CS1061` (`CurrentIndex` no existía) |

Tasks 1 (reenvío puro, sin lógica de decisión nueva), 4, 5 y 6 (UI/`MediaPlayer`/layout real, no aislable) sin test automatizado — mismo precedente que el resto de la UI del repo, verificadas con build limpio + prueba manual real (ver abajo).

## Verificación — evidencia exacta de esta sesión

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores. (todas las tasks, y de nuevo en main tras el merge)

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  Task 1 → 124/124
  Task 2 → 126/126
  Task 3 → 128/128
  Task 4 → 128/128 (sin tests nuevos)
  Task 5 → 128/128 (sin tests nuevos)
  Task 6 → 128/128 (sin tests nuevos, sólo XAML)
  Fix de la revisión final → 129/129 (+1: CurrentIndex)
  main tras el merge → 129/129 (confirmado de nuevo, evidencia fresca de esta sesión)

git diff --check → sin errores en ninguna task
git status --short → limpio antes de cada commit y tras el merge
```

## Prueba manual — GUI real, capturas reales, en los dos tamaños

A diferencia de una verificación sólo por lectura de código, esta sesión ejecutó la app real (`Renuevo.Presenter.exe` Release) contra la base de datos real del usuario (sólo lectura de biblioteca/playlist ya existentes — no se modificó ningún dato persistente; se reprodujo un medio ya existente del usuario, no se importó nada nuevo). Automatizado con PowerShell (UI Automation para clicks/selección de controles + `user32.dll`/`System.Drawing.Graphics.CopyFromScreen` para capturas), con **dos monitores físicos reales** disponibles en la máquina de desarrollo: la salida PÚBLICO real se abrió en el monitor externo (`DISPLAY1`) mientras `MainWindow` se capturaba en el monitor primario. (La salida ESCENARIO no se pudo abrir simultáneamente porque sólo hay un monitor no-primario disponible en esta máquina de desarrollo — `DisplaySelection.CanOpenOutputs` exige dispositivos distintos para cada salida; el mirror de ESCENARIO no depende de que esa ventana esté abierta, según el diseño, así que esto no bloqueó la verificación de su texto/resaltado.)

Confirmado, con capturas reales guardadas sólo en el scratchpad de la sesión (no en el repositorio):

- **Video en movimiento real, mismo frame que la salida física:** con un medio real reproduciéndose, el mirror PÚBLICO EN VIVO de `MainWindow` mostró exactamente el mismo fotograma (composición idéntica de la imagen león/cordero) que la ventana `PublicOutputWindow` real abierta en el segundo monitor — confirma la arquitectura central del diseño (un solo `MediaPlayer`, `VideoDrawing` adicional sólo agrega composición).
- **Blackout:** mirror PÚBLICO pasó a negro total (video y texto ocultos); la salida física real también, en el mismo instante. El mirror ESCENARIO no se vio afectado (correcto, Blackout es sólo-público).
- **Limpiar texto:** mirror PÚBLICO mostró el video sin el texto de la diapositiva; la salida física real igual.
- **Limpiar fondo:** mirror PÚBLICO mostró el texto sobre fondo negro (video oculto, no pausado); la salida física real igual.
- **Grilla de diapositivas — canción sin secciones múltiples:** al cargar "CAMINANDO YO VOY" (una sola sección, sin tabs visibles) aparecieron 6 tarjetas numeradas; la tarjeta 1 en verde (EN VIVO), la 2 en naranja (Siguiente). "Siguiente" avanzó el resaltado a 2/3 correctamente, sincronizado con el texto de ambos mirrors. Click directo en la tarjeta 4 saltó ahí (`MoveTo`), resaltando 4/5 — confirma navegación por click end-to-end.
- **Grilla — versículo bíblico (el caso que estaba roto antes del fix):** al cargar un versículo desde la lista del servicio, la única tarjeta sintética se resaltó correctamente en verde — confirma en vivo que el fix de `CurrentIndex` corrigió el caso que `ReferenceEquals` nunca resolvía.
- **Maximizada (1936×1048, resolución real del monitor primario del usuario):** mirrors mantienen su tamaño fijo (no se estiran, según diseño), grilla visible debajo sin cortes, métricas/salidas visibles sin recorte, panel izquierdo aprovecha el alto extra (mismo comportamiento ya fijado en la Task 34). Espacio libre remanente por debajo de la grilla/métricas en la columna derecha — mismo criterio ya aceptado en la Task 34 (no es una lista con espacio desperdiciado, es contenido de tamaño fijo).
- **900×820 (tamaño por defecto):** todo visible, nada cortado, mismo resultado que las capturas intermedias de arriba.

No se probó la sección repetida (Verso-Coro-Verso-Coro) contra la app real porque ninguna canción de la biblioteca actual del usuario tiene una sección repetida en su secuencia — el caso está cubierto por el test automatizado (`BuildSlideGridGroupsSlidesBySectionWithAbsoluteIndex`) y por el razonamiento código-a-código verificado dos veces (revisor final + re-revisor), pero no por una captura en vivo.

## Concerns / pendientes

- **Pendiente explícito del usuario, no hecho en esta sesión:** falta agregar al protocolo `docs/testing/n3060-prototype-acceptance.md` un paso para medir el impacto de rendimiento del mirror (FPS/pausa máxima) con las tres superficies de composición activas a la vez, en el equipo mínimo N3060 — ver sección 8 del diseño. El diseño ya deja documentado un plan B (degradar el mirror a frame estático si el impacto medido es alto) sin necesidad de rediseñar si ese paso, cuando se ejecute, encuentra un problema.
- No se abrió la salida ESCENARIO física durante la prueba manual (sólo un monitor externo disponible en esta máquina de desarrollo, no es el rig N3060 de dos salidas) — el mirror de ESCENARIO se verificó contra `_session` directamente (que es exactamente lo que hace también la ventana real, sin depender uno del otro), pero no hubo una comparación pixel-a-pixel contra una `StageOutputWindow` real abierta.
- No se probó en vivo el caso de sección repetida (Verso-Coro-Verso-Coro) por falta de una canción así en la biblioteca actual del usuario — cubierto por test automatizado y por doble revisión de código, no por captura real.
- `PresentationSession`/`PresentationItemSnapshot` siguen siendo la lista plana que ya consumían `PublicOutputWindow`/`StageOutputWindow` — confirmado sin cambios de contrato (sólo se agregaron `MoveTo`/`CurrentIndex`, ambos aditivos).
- `PublicOutputWindow`/`StageOutputWindow` no pasaron a depender de la agrupación por sección ni del mirror — confirmado, ningún archivo de esos dos tocado en toda la etapa.
- Ninguna dependencia NuGet nueva.
- Todos los commits de esta etapa son locales; no se ejecutó `git push` en ningún momento.
- Se encontró y removió un `.git/index.lock` obsoleto (0 bytes, de una sesión anterior, sin proceso git vivo sosteniéndolo) antes de poder mergear — no se forzó nada mientras había duda de que un proceso real lo tuviera tomado.
- La revisión final de rama se interrumpió una vez por un error de límite de gasto mensual de la API; se reanudó el mismo agente sin pérdida de contexto ni de trabajo.

## Commits

Todos locales, sin `push` (fusionados a `main` por fast-forward):

```
ef57d26 docs: add approved plan and design for live mirror + slide grid (stage 37)
16dd941 feat: expose BackgroundPlayer layer brushes and opacity for mirroring
c9c67b2 feat: add PresentationSession.MoveTo for direct slide navigation
48f21d3 feat: derive slide-grid sections from song structure
6556495 feat: add live-rendered PUBLIC/STAGE mirrors to MainWindow
df9c76a feat: add the section-grouped slide grid to MainWindow
cd4b7a6 feat: reorganize the MainWindow right column around the live mirrors and slide grid
dd4faf6 fix: highlight slide-grid cards by absolute index, not object identity
359e27a fix: match mirror text limits and stage margin to real outputs
```

## Estado final del repositorio

```
git status --short → limpio (antes de agregar este mismo reporte)

git log -3 --oneline --decorate
359e27a (HEAD -> main) fix: match mirror text limits and stage margin to real outputs
dd4faf6 fix: highlight slide-grid cards by absolute index, not object identity
cd4b7a6 feat: reorganize the MainWindow right column around the live mirrors and slide grid

git worktree list
C:/Users/pmpel/projects/renuevo-presenter         359e27a [main]
C:/Users/pmpel/projects/renuevo-presenter-stage3  6b31bfe [stage3-media-library]
C:/Users/pmpel/projects/renuevo-presenter-stage3b 4d54eca [stage3b-playback-profiles]
(worktree y rama live-mirror-and-slide-grid eliminados tras el merge)
```

Todos los commits de esta sesión son locales; no se ejecutó `git push`.
