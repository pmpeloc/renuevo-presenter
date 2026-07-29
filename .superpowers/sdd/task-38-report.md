# Task 38 — reestructurar MainWindow a 3 columnas (Task 7 del plan de espejo+grilla)

Fecha: 2026-07-29

Rama: `main` (repositorio principal, sin worktree — corrección puntual de un solo commit sobre el trabajo ya cerrado en [task-37-report.md](task-37-report.md)).

Depende de: `docs/superpowers/specs/2026-07-30-live-mirror-and-slide-grid-design.md` sección 10 (agregada), `docs/superpowers/plans/2026-07-30-live-mirror-and-slide-grid.md` Task 7 (agregada). Sigue a [task-37-report.md](task-37-report.md).

## Contexto

El usuario reportó con capturas reales de su propia sesión (`MainWindow` maximizada, 1920×1055, canción cargada, grilla con 7 tarjetas) que la ventana quedaba partida en dos columnas de 50/50 desproporcionadas — "un problema grave de diseño" en sus palabras. La Task 37 había metido los espejos y la grilla de diapositivas nueva dentro de la columna derecha existente, en vez de darle a la grilla su propia columna como el mockup original (sidebar angosto / grilla dominante / espejos+métricas). El usuario aclaró explícitamente que el foco no era agrandar los espejos, sino dejar de desperdiciar la mitad de la ventana en un sidebar que no lo necesita, y compartió el mockup real durante la sesión (no estaba adjunto en el hilo previo).

## Cambios

Sólo `src/Renuevo.Presenter/MainWindow.xaml` y `src/Renuevo.Presenter/Themes/DarkTheme.xaml` (sin cambios en `.xaml.cs` — `SlideGridHost` es el mismo control, sólo cambió dónde vive en el árbol visual, confirmado sin tocar código).

### 1. Tres columnas en vez de dos

Fila 1 de `OperatorSurface` pasó de 2 `ColumnDefinition Width="*"` a 3: sidebar `6*`, grilla `9*`, espejos+métricas `6*` (el diseño sugería 5*/9*/7* como referencia; terminé en 6*/9*/6* tras compararlo contra capturas reales — el sidebar necesitaba un poco más de ancho para que los botones "Importar de FreeShow…/Nueva canción…/Editar" no hicieran wrap a 3 líneas, y la columna derecha se pudo angostar un punto porque los espejos se achicaron, ver punto 3). `SlideGridHost` se sacó de la `StackPanel` que compartía con los espejos y pasó a su propio `ScrollViewer`/`StackPanel` en la columna central, con un título "Diapositivas" nuevo (mismo patrón de encabezado en negrita que ya usa el resto de la ventana).

### 2. Espejos apilados verticalmente

El mockup real muestra PÚBLICO EN VIVO arriba y ESCENARIO debajo (no lado a lado). Además, lado a lado no entraban los dos en la columna derecha angostada a 900px de ancho (probado: con `Orientation="Horizontal"` el segundo espejo quedaba completamente cortado, sin scrollbar visible porque `HorizontalScrollBarVisibility="Disabled"`). Cambié la `StackPanel` contenedora a orientación vertical (default) y ajusté el margen del segundo espejo de `16,0,0,0` a `0,16,0,0`. Tamaño de cada espejo reducido de 224×126 a 200×112 (sigue siendo 16:9) para que la columna derecha angostada los siga conteniendo con margen de sobra — el usuario aclaró que agrandar los espejos no era el foco, pero no dijo que no pudieran achicarse levemente si hacía falta para que entraran; es un cambio de tamaño, no de protagonismo.

### 3. Bug real encontrado y corregido: `Expander`/`TabControl` sin tema oscuro (causa raíz, no sólo falta de espacio)

El plan pedía diagnosticar por qué el `Expander`/`ListBox` de resultados de canciones (`SongResultsListBox`, categoría "Sin categoría") se veía con sólo 2 líneas y flechitas de scroll diminutas, y explícitamente pedía no asumir que angostar la columna alcanzaba. Con capturas reales confirmé que **no alcanzaba**: incluso en la ventana maximizada, con espacio de sobra, el header "Sin categoría" era completamente invisible (mismo bug que ya se había encontrado y corregido para `Button`/`ComboBox`/`TabItem` en la Task 33 — la plantilla Aero2 por default de estos controles no enruta `Background`/`Header` a través de `Setter`s simples). Confirmé la causa poniendo un `Background="Magenta"` de depuración temporal en el `ToggleButton` interno del `Expander`: con eso visible, quedó claro que la plantilla nunca se aplicaba a menos que se defina explícitamente.

Corrección en `Themes/DarkTheme.xaml` (mismo patrón que `Button`/`ComboBox`/`TabItem`, `ControlTemplate` completo):
- `Expander`: `ToggleButton` de header con flecha (▶/▼ según `IsExpanded`) + texto del `Header` bindeado por `RelativeSource AncestorType=Expander`, y `ContentPresenter` del contenido gateado por `IsExpanded` (`Visibility` Collapsed/Visible vía trigger).
- `TabControl`: también le faltaba plantilla propia — con capturas de depuración confirmé que su `ContentPresenter` (`SelectedContent`) no estaba reclamando de forma confiable el alto real de la fila `*` que le tocaba en el `Grid`. Plantilla nueva con `Grid.RowDefinitions="Auto,*"` explícito (tabs arriba, contenido abajo con `Height="*"` forzado) para que el contenido efectivamente use el 100% del alto asignado al control, no sólo su tamaño natural.

### 4. Ajustes de espacio para que el fix del Expander sea legible incluso a 900×820

Corregir la plantilla resolvió el bug de raíz (confirmado en la ventana maximizada, donde sobra espacio), pero a 900×820 el presupuesto total de alto del sidebar seguía siendo muy ajustado — confirmado con capturas de depuración con fondos de color en cada contenedor (`Grid` de 3 columnas, `StackPanel` de Cola multimedia, `TabControl`, `DockPanel` de la pestaña Biblioteca) que revelaron que "Cola multimedia" (franja de ancho completo, `Height="Auto"`) consumía una porción grande y desproporcionada del alto total disponible para toda la fila de 3 columnas. Ajustes, todos en `MainWindow.xaml`:
- Fila de `PlaylistItemsListBox` (Lista del servicio) pasó de `MinHeight="80"` a `MinHeight="50"`; fila del `TabControl` de Biblioteca/Biblia pasó de compartir peso igual (`*`/`*`) a `6*` contra `1*` — la sección de Biblioteca es la dominante del sidebar en el mockup.
- `TabControl` (Biblioteca/Biblia) ganó `MinHeight="220"` como piso explícito, para que el header del `Expander` sea legible incluso cuando el `Grid` le daría menos por el peso de estrella.
- Botones "Importar de FreeShow…/Nueva canción…/Editar": `Padding` reducido de `12,6` a `8,4` para que entren en una sola fila a 900px de ancho en vez de hacer wrap a 2-3 líneas (cada línea de wrap le restaba espacio al header/lista de abajo).
- `MediaListBox` (Cola multimedia): `MaxHeight` reducido de 140 a 90 — libera presupuesto de alto para el resto de la fila sin perder funcionalidad (sigue siendo una tira horizontal con scroll).

### 5. `Cola multimedia` y la barra Anterior/Siguiente

`Grid.ColumnSpan` de "Cola multimedia" pasó de 2 a 3. La barra "Anterior/Siguiente" **no necesitó cambios** — vive en `Grid.Row="2"` del `Grid` raíz `OperatorSurface`, que no tiene columnas propias (siempre fue ancho completo); confirmado por lectura del XAML antes de tocar nada, sin cambios innecesarios.

## TDD / verificación automatizada

Sin test nuevo: layout visual + plantillas de control puras, sin lógica nueva — mismo precedente que las Tasks 1, 5 y 6 anteriores.

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 129, Omitido: 0, Total: 129, Duración: 3-6 s (repetido varias veces durante la sesión, siempre en verde — la task no tocó ninguna clase con lógica testeada)

git diff --check → exit 0, sin errores de whitespace
git status --short → limpio antes del commit, salvo los 4 archivos de esta task
```

## Prueba manual — GUI real, capturas reales, comparadas contra el mockup

Ejecutada contra la app real (`Renuevo.Presenter.exe` Release), base de datos real del usuario (sólo lectura de biblioteca/playlist ya existentes, nada modificado), con UI Automation + `System.Drawing.Graphics.CopyFromScreen` para automatizar clicks y capturas sin intervención manual. El proceso de diagnóstico del bug del `Expander`/`TabControl` requirió **más de 10 ciclos de build+captura** con marcadores de depuración (fondos de color temporales: magenta, lime, cyan, yellow, orange) para aislar la causa raíz real en vez de asumir — cada uno confirmado visualmente antes de avanzar al siguiente ajuste, exactamente lo que pedía el plan ("no asumas que achicar el ancho resuelve esto").

Confirmado con capturas reales en los dos tamaños:

- **900×820 (tamaño por defecto):** 3 columnas claramente diferenciadas — sidebar angosto (Lista del servicio + Biblioteca/Biblia), grilla de diapositivas central con 6 tarjetas visibles (1 por fila a este ancho, resaltado EN VIVO/Siguiente correcto), espejos PÚBLICO EN VIVO/ESCENARIO apilados a la derecha sin recorte ni scrollbar horizontal. El `Expander` "▼ Sin categoría" de Biblioteca es visible y legible (antes invisible por completo), con scrollbar propio para llegar a las canciones — no hay espacio para mostrar todas sin scroll a este tamaño, pero ya no aparenta estar roto/vacío. Sin superposición con "Cola multimedia" (queda con espacio de separación real, confirmado visualmente).
- **Maximizada (1936×1048, resolución real del monitor primario del usuario):** coincide de cerca con el mockup — grilla de diapositivas en 2 columnas de tarjetas grandes y legibles (7 tarjetas, "1. Caminando yo voy..." en verde EN VIVO, "2. el me da su amor..." en naranja Siguiente), `Expander` "Sin categoría" completamente expandido mostrando ambas canciones sin necesidad de scroll, espejos apilados con buen tamaño, "Fondo de video"/"Salidas"/métricas visibles debajo sin recorte.

Capturas guardadas sólo en el scratchpad de la sesión (no en el repositorio), incluyendo las intermedias de depuración con marcadores de color usadas para diagnosticar el bug del `Expander`/`TabControl`.

## Concerns / pendientes

- El `Expander`/`ListBox` de "Sin categoría" a 900×820 muestra el header correctamente pero requiere scroll para ver las canciones (no hay espacio para header + lista completa simultáneamente en una ventana de sólo 820px de alto con un sidebar angosto). Esto es un límite real de espacio, no un bug — confirmado que la causa raíz (plantilla del `Expander`) está resuelta porque a mayor tamaño de ventana (maximizada) se ve completo sin scroll.
- Los espejos se achicaron de 224×126 a 200×112 para entrar en la columna angostada — es un cambio de tamaño (no de protagonismo ni de la arquitectura de composición ya validada en la Task 37), el usuario puede pedir ajustarlo si lo prefiere más grande a costa de otra proporción.
- El bug del `Expander`/`TabControl` sin tema oscuro es exactamente la misma clase de problema que ya afectó a `Window`/`Button`/`ComboBox`/`TabItem` en sesiones anteriores (Task 33 y commits recientes de esta rama) — vale la pena, en una futura sesión de limpieza, auditar si queda algún otro control nativo de WPF en el repo con `Style` de sólo `Setter`s (sin `ControlTemplate`) que pueda tener el mismo problema latente sin haberse notado aún porque no se probó con captura real.
- No se tocó `PresentationSession`/`PresentationItemSnapshot`/`PublicOutputWindow`/`StageOutputWindow`/`BackgroundPlayer` — confirmado por el diff (sólo `MainWindow.xaml` y `Themes/DarkTheme.xaml`).
- Ninguna dependencia NuGet nueva.
- El commit es local; no se ejecutó `git push` en ningún momento.
- Pendiente igual que en el reporte anterior (Task 37), sin tocar en esta sesión: agregar al protocolo `docs/testing/n3060-prototype-acceptance.md` el paso de medición de rendimiento del espejo en el equipo mínimo.

## Commit

Local, sin `push`:

```
2503b39 fix: restructure MainWindow into three columns matching the mockup proportions
```

Incluye `MainWindow.xaml`, `Themes/DarkTheme.xaml`, y los cambios ya presentes (sin commitear desde la sesión anterior) en `docs/superpowers/plans/2026-07-30-live-mirror-and-slide-grid.md` (Task 7) y `docs/superpowers/specs/2026-07-30-live-mirror-and-slide-grid-design.md` (sección 10) — la documentación que motivó y aprobó esta corrección, agregada en la sesión anterior pero aún no commiteada.

## Estado final del repositorio

```
git status --short → limpio (antes de agregar este mismo reporte)

git log -3 --oneline --decorate
2503b39 (HEAD -> main) fix: restructure MainWindow into three columns matching the mockup proportions
98ea218 docs: report the live mirror and slide grid work (task 37)
359e27a fix: match mirror text limits and stage margin to real outputs
```

Todos los commits de esta sesión son locales; no se ejecutó `git push`.
