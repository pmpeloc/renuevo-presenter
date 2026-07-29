# Espejo en vivo renderizado + grilla de diapositivas por sección — plan

**Goal:** reemplazar el panel "Actual/Siguiente" de texto plano de `MainWindow` por un espejo en vivo (video incluido) de PÚBLICO y ESCENARIO, más una grilla de diapositivas del ítem cargado agrupada por sección, con resaltado EN VIVO/Siguiente y navegación por click.

**Depende de:** `docs/superpowers/specs/2026-07-30-live-mirror-and-slide-grid-design.md` (aprobado 2026-07-30).

**Global Constraints:** sin dependencias nuevas. El mirror de video reutiliza el `MediaPlayer` que ya administra `BackgroundPlayer` (no crea un segundo decodificador). `PresentationSession`/`PresentationItemSnapshot` siguen siendo una lista plana — no se les agrega el concepto de "sección", eso vive aparte en `MainWindow`. `PublicOutputWindow`/`StageOutputWindow` no se convierten en dependencias del mirror ni viceversa (los espejos son controles nuevos dentro de `MainWindow`).

---

## Task 1: exponer brushes y opacidad de `BackgroundPlayer` para el mirror

**Archivos:** modificar `Media/BackgroundPlayer.cs`; sin test nuevo dedicado si no hay lógica de decisión nueva más allá de exponer estado ya existente (confirmar al implementar: si `LayerOpacityChanged` sólo reenvía valores que `SetOpacity` ya calculaba, no hace falta test unitario nuevo — `MediaPlayer` no es testeable de forma aislada, mismo precedente que el resto de esta clase, que hoy no tiene tests).

- [ ] Agregar propiedades públicas de sólo lectura `LayerABrush`/`LayerBBrush` (los `DrawingBrush` de `_slotA`/`_slotB`, ya existen internamente).
- [ ] Agregar un evento `LayerOpacityChanged(object sender, LayerOpacityChangedEventArgs)` (o dos eventos simples `LayerAOpacityChanged`/`LayerBOpacityChanged` con `double`) que se dispare en cada punto donde hoy se llama `SetOpacity` — revisar todos los call sites (`PlayCoreAsync`, `TransitionCompatibleAsync`, `TransitionSmoothAsync`, `SwapSlots`, `OnSlotPlaybackFailed`) antes de decidir la forma final del evento.
- [ ] Confirmar que `BackgroundPlayer` sigue sin conocer los `Rectangle` del mirror — sólo expone brush + opacidad, quien los consume decide qué hacer.
- [ ] Build Release + suite completa (sin regresiones) + commit (`feat: expose BackgroundPlayer layer brushes and opacity for mirroring`).

## Task 2: `PresentationSession.MoveTo(index)`

**Archivos:** modificar `Presentation/PresentationSession.cs`; test en `tests/Renuevo.Presenter.Tests/Presentation/PresentationSessionTests.cs`.

- [ ] **RED:** `PresentationSessionTests.MoveToJumpsDirectlyToGivenIndexAndNotifiesCurrentAndNext` — cargar un ítem con varias diapositivas, `MoveTo(3)`, confirmar que `Current` es la diapositiva 3 y que dispara `PropertyChanged` para `Current`/`Next` (mismo patrón que `MoveNext`). Casos límite: índice fuera de rango (negativo o `>= Slides.Count`) no debe lanzar ni mover el índice — confirmar con un test adicional `MoveToIgnoresOutOfRangeIndex`.
- [ ] **GREEN:** implementar `MoveTo`, mismo estilo que `MoveNext`/`MovePrevious` (valida rango, actualiza `_slideIndex`, llama `NotifySlides()`).
- [ ] Suite completa + commit (`feat: add PresentationSession.MoveTo for direct slide navigation`).

## Task 3: agrupación por sección desde `PresentationSnapshotBuilder`

**Archivos:** nuevo `Presentation/SlideGridSection.cs` (o `Library/SlideGridSection.cs` — decidir el namespace más natural al implementar, probablemente `Library` porque depende de `SongRecord`); modificar `Library/PresentationSnapshotBuilder.cs`; test en `tests/Renuevo.Presenter.Tests/Library/PresentationSnapshotBuilderTests.cs`.

- [ ] **RED 1:** `PresentationSnapshotBuilderTests.BuildSlideGridGroupsSlidesBySectionWithAbsoluteIndex` — canción con 2+ secciones en su `Sequence` (algunas repetidas, ej. Verso-Coro-Verso-Coro, como el uso real de una canción), confirmar que cada `SlideGridSection` tiene el `Label` correcto y que el índice absoluto de cada tarjeta coincide con su posición real en la lista plana que devuelve `FromSong`.
- [ ] **RED 2:** `PresentationSnapshotBuilderTests.BuildSlideGridForVerseReturnsSingleUnlabeledSection` — para un ítem armado con `FromVerse` (sin secciones), confirmar que se sintetiza una única sección sin tabs visibles (ej. `Label = null` o una constante que `MainWindow` interprete como "sin tabs" — decidir el contrato exacto al implementar).
- [ ] **GREEN:** nuevo método `PresentationSnapshotBuilder.BuildSlideGrid(...)` (o devolver una tupla `(PresentationItemSnapshot, IReadOnlyList<SlideGridSection>)` desde `FromSong`/`FromVerse` — decidir cuál ensucia menos las firmas existentes; los call sites de `FromSong`/`FromVerse` en `MainWindow` ya existen y hay que revisarlos todos antes de cambiar la firma).
- [ ] Suite completa + commit (`feat: derive slide-grid sections from song structure`).

## Task 4: espejo PÚBLICO EN VIVO + ESCENARIO en `MainWindow`

**Archivos:** modificar `MainWindow.xaml`/`.xaml.cs`.

- [ ] Dos miniaturas 16:9 lado a lado en la fila superior de la columna derecha (reemplazando el inicio del `ScrollViewer` actual), cada una con su propio par de `Rectangle` (Fill = `BackgroundPlayer.LayerABrush`/`LayerBBrush` de la Task 1) para el fondo, más un `TextBlock` bindeado a `Current.Text`/`Next.Text` del mismo `_session` que ya usa el resto de `MainWindow` (mismo `DataContext`, sin duplicar estado).
- [ ] `MainWindow` se suscribe a `LayerOpacityChanged` (Task 1) para replicar la opacidad de cada capa en sus propios `Rectangle`, igual que hace `PublicOutputWindow` internamente.
- [ ] El mirror de PÚBLICO respeta `IsPublicBlackout`/`IsPublicTextCleared`/`IsPublicBackgroundCleared` (ya son parte de `_session`, bindear `Visibility` igual que en `PublicOutputWindow.xaml`).
- [ ] El mirror de ESCENARIO replica el layout de `StageOutputWindow` (Actual/Siguiente/reloj) — decidir al implementar si vale la pena extraer un `UserControl` compartido o si alcanza con duplicar el XAML (pregunta abierta de la sección 7 del diseño).
- [ ] Sin test automatizado (layout visual + `MediaPlayer` real, no testeable de forma aislada — mismo precedente que el resto de la UI del repo). Prueba manual obligatoria: con un fondo de video real reproduciéndose y las salidas físicas abiertas, confirmar que el mirror muestra exactamente el mismo frame (o suficientemente cercano dado que son composiciones separadas) que las salidas reales, en los dos tamaños de ventana (900×820 y maximizada), y que Blackout/Limpiar texto/Limpiar fondo se reflejan también en el mirror.
- [ ] Build Release + suite completa + `git diff --check` + commit (`feat: add live-rendered PUBLIC/STAGE mirrors to MainWindow`).

## Task 5: grilla de diapositivas por sección en `MainWindow`

**Archivos:** modificar `MainWindow.xaml`/`.xaml.cs`.

- [ ] Construir la agrupación (Task 3) en el mismo punto donde hoy se llama `PresentationSnapshotBuilder.FromSong`/`FromVerse` (revisar todos los call sites: `OnLoadSongNow`, `OnLoadPlaylistItem`, `OnLoadBibleVerseNow`, y cualquier otro que cargue un ítem), guardarla en un campo nuevo (ej. `_loadedSections`).
- [ ] UI: si hay más de una sección con `Label` real, `TabControl` con una pestaña por sección (mismo tema oscuro ya existente); si es una sola sección sintética (versículo), mostrar la grilla sin tabs. Cada pestaña contiene un `ItemsControl`/`WrapPanel` de tarjetas numeradas con el texto de la diapositiva.
- [ ] Resaltado: comparar cada tarjeta contra `_session.Current`/`Next` por identidad de `SlideSnapshot` (no por índice), borde verde para EN VIVO y naranja para Siguiente — reutilizar `AccentBrush`/`DangerBrush`/nombres del tema oscuro donde corresponda, agregar un brush nuevo si hace falta un verde/naranja que no exista todavía en `Themes/DarkTheme.xaml`.
- [ ] Click en una tarjeta llama `_session.MoveTo(índiceAbsoluto)` (Task 2).
- [ ] Sin test automatizado (layout + interacción visual). Prueba manual: cargar una canción con varias secciones, confirmar que las tarjetas se agrupan correctamente, que el resaltado EN VIVO/Siguiente sigue a `Anterior`/`Siguiente` y a los clicks en las tarjetas, y que cargar un versículo bíblico muestra la grilla sin tabs.
- [ ] Build Release + suite completa + `git diff --check` + commit (`feat: add the section-grouped slide grid to MainWindow`).

## Task 6: reordenar la columna derecha de `MainWindow`

**Archivos:** modificar `MainWindow.xaml` (sólo disposición, sin lógica nueva).

- [ ] Orden final: espejos (Task 4) arriba, grilla (Task 5) debajo, luego el contenido que ya existía (Fondo de video, Salidas, métricas) sin cambios de comportamiento.
- [ ] Prueba manual **en los dos tamaños** (900×820 y maximizada, mismo criterio que la Task 6 del plan anterior — no alcanza con probar uno solo), confirmando que nada queda cortado ni con espacio desperdiciado.
- [ ] Build Release + suite completa + `git diff --check` + commit (`feat: reorganize the MainWindow right column around the live mirrors and slide grid`).

## Revisión independiente después de cada tarea

Mismo patrón de siempre: RED/GREEN real donde aplique, build Release + suite completa + `git diff --check`/`git status --short` con resultado exacto, commit local sin `push`, después de cada task.

## Task 7: reestructurar `MainWindow` a 3 columnas (corrección post-implementación)

**Motivo:** ver sección 10 de `docs/superpowers/specs/2026-07-30-live-mirror-and-slide-grid-design.md`. La Task 37 (Tasks 1-6 de este plan) dejó la ventana partida en 2 columnas de 50/50, con la grilla de diapositivas apretada junto a los espejos en la columna derecha, en vez de las 3 columnas del mockup (sidebar angosto / grilla dominante / espejos). Reportado por el usuario con capturas reales como "un problema grave de diseño".

**Archivos:** modificar `MainWindow.xaml` (sólo disposición; revisar si `MainWindow.xaml.cs` necesita ajustes en `SlideGridHost` u otros nombres al moverlos de contenedor — no debería, es el mismo control, sólo cambia dónde vive en el árbol visual).

- [ ] Cambiar la fila 1 de `OperatorSurface` de 2 a 3 `ColumnDefinition`: sidebar (hoy Grid.Column="0"), grilla (columna nueva), espejos+Fondo de video+Salidas+métricas (hoy Grid.Column="1"). Proporciones de referencia `5*`/`9*`/`7*` (sección 10 del diseño), ajustables contra capturas reales comparadas con el mockup.
- [ ] Sacar `SlideGridHost` (y su `TextBlock` de título si corresponde) de la `StackPanel` dentro del `ScrollViewer` de la columna derecha, y moverlo a la nueva columna central, con más ancho disponible.
- [ ] Angostar el sidebar (Lista del servicio + `TabControl` Biblioteca/Biblia) a la proporción nueva; revisar si el `Expander`/`ListBox` de resultados de canciones (`SongResultsListBox`) necesita algo más que angostar la columna para dejar de verse con sólo 2 líneas visibles y flechas de scroll diminutas — diagnosticar si es un problema de altura no propagada en los contenedores anidados (`ScrollViewer` → `ItemsControl` → `Expander` → `ListBox`) antes de asumir que angostar alcanza.
- [ ] "Cola multimedia" y la barra de Anterior/Siguiente siguen ocupando el ancho completo (`Grid.ColumnSpan`) — ajustar el `ColumnSpan` de 2 a 3 donde corresponda.
- [ ] Sin test automatizado (layout visual puro). Prueba manual **obligatoria en los dos tamaños** (900×820 y maximizada), esta vez comparando visualmente contra el mockup original además de confirmar que nada se corta — mismo criterio que la Task 6 del plan de rediseño visual, con el agregado de comparación visual directa contra el mockup.
- [ ] Build Release + suite completa + `git diff --check` + commit (`fix: restructure MainWindow into three columns matching the mockup proportions`).

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que `BackgroundPlayer`/`BackgroundSlot` siguen usando un único `MediaPlayer` por capa — el mirror no debe abrir un segundo `MediaPlayer` sobre el mismo archivo.
- [ ] Confirmar que `PresentationSession`/`PresentationItemSnapshot` siguen siendo la lista plana que ya consumen `PublicOutputWindow`/`StageOutputWindow`, sin romper su contrato.
- [ ] Confirmar que `PublicOutputWindow`/`StageOutputWindow` no pasan a depender de la nueva agrupación por sección (viven en `MainWindow`).
- [ ] Confirmar que no se agregó ninguna dependencia NuGet nueva.
- [ ] Confirmar que todos los commits son locales y no hay `push`.
- [ ] Agregar el paso de medición de rendimiento del mirror al protocolo de aceptación física N3060 (`docs/testing/n3060-prototype-acceptance.md`) antes de ejecutar esa prueba — pendiente, no bloquea este plan pero sí la aceptación final.
