# Task 34 — corregir layout no responsivo al maximizar (Task 6 del plan de rediseño visual)

Fecha: 2026-07-30

Rama: `main` (repositorio principal).

Depende de: `docs/superpowers/specs/2026-07-29-ui-refresh-design.md` sección 8, `docs/superpowers/plans/2026-07-29-ui-refresh.md` Task 6. Sigue a [task-33-report.md](task-33-report.md).

## Contexto

La Task 33 (rediseño visual) se verificó sólo al tamaño por defecto de la ventana (900×820). El usuario reportó que al maximizar `MainWindow` el layout no aprovechaba el espacio nuevo: `PlaylistItemsListBox` tenía `Height="110"` fijo y no crecía, y "Cola multimedia" (`MediaListBox`) estaba embebida en la columna derecha (mitad del ancho) dentro de un `ScrollViewer`/`StackPanel`, así que ni crecía en alto ni usaba el ancho completo al maximizar. Causa raíz confirmada por el usuario: la Task 33 nunca se probó con la ventana maximizada.

## Cambios

Sólo `src/Renuevo.Presenter/MainWindow.xaml` (sin cambios en `.xaml.cs`; el `ItemsPanel` de `MediaListBox` se ajustó declarativamente):

1. **Panel izquierdo aplanado a un único `Grid`** (antes: `Grid` de 2 filas `Auto`/`*` con un `Grid` interno de 5 filas `Auto` como fila 0, más el `TabControl` como fila 1). Ahora es un solo `Grid` con filas `Auto, Auto, Auto, *[MinHeight=80], Auto, *`: `PlaylistItemsListBox` pasó de `Height="110"` fijo a la fila `*` con `MinHeight="80"`, y el `TabControl` de Biblioteca/Biblia quedó en la última fila `*`. Al ser ambas filas `*`, comparten proporcionalmente el alto extra al maximizar.
2. **"Cola multimedia" movida fuera de la columna derecha.** El `Grid` de dos columnas (fila 1 de `OperatorSurface`) ganó `RowDefinitions` (`*` para el contenido de las dos columnas, `Auto` para la franja nueva). La sección completa "Cola multimedia" (título, botón "Importar medio…", radios de perfil, aviso de alta calidad, `MediaListBox`) se movió a una `StackPanel` en `Grid.Row="1" Grid.ColumnSpan="2"`, franja horizontal de ancho completo debajo de las dos columnas y arriba de la barra Anterior/Siguiente — se dejó sólo la sección "Cola multimedia" en la columna derecha, no sólo el `ListBox` suelto (dejar el título/botones ahí habría quedado huérfano).
3. **`MediaListBox` pasó a tira horizontal**: `ItemsPanel` cambiado a `StackPanel Orientation="Horizontal"` (antes vertical implícito), `ScrollViewer.HorizontalScrollBarVisibility="Auto"` / `ScrollViewer.VerticalScrollBarVisibility="Disabled"` como propiedades adjuntas (sin envolver en otro `ScrollViewer`, WPF ya expone el `ScrollViewer` interno del `ListBox` vía propiedades adjuntas), `MaxHeight` bajado de 160 a 140, cada item con `Width="240"` fijo (antes ocupaba el ancho completo de la columna) para que se vea como tarjetas en fila.
4. **Columna derecha (Actual/Siguiente, Fondo de video, Salidas, métricas)**: revisada tras las capturas — no se tocó. No es una lista, es un `StackPanel` de etiquetas/valores; el espacio libre remanente al maximizar no es contenido cortado ni una lista desperdiciada, así que cambiarla a `Grid` habría sido sobre-ingeniería no pedida por el bug reportado.

## Verificación — evidencia exacta de esta sesión

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 124, Omitido: 0, Total: 124, Duración: 3 s

git diff --check
  → exit 0 (sólo avisos de normalización LF→CRLF en los .md, no errores de whitespace)
```

Sin test automatizado: es layout visual puro, sin lógica nueva (mismo precedente que Tasks 1 y 5 del plan original).

## Prueba manual — confirmada en LOS DOS tamaños, con capturas reales

A diferencia de la sesión de la Task 33, esta vez se probó explícitamente en dos tamaños, contra la app real (`dotnet run`/ejecutable Release) y la base de datos real del usuario (sólo lectura — no se modificó ningún dato, no se importaron medios, no se guardó ninguna captura en el repositorio). Automatizado con un script de PowerShell (`Start-Process` + `user32.dll ShowWindow`/`GetWindowRect` + `System.Drawing.Graphics.CopyFromScreen`) para lanzar, redimensionar/maximizar y capturar sin intervención manual del mouse:

- **Tamaño por defecto (900×820):** `PlaylistItemsListBox` ocupa notablemente más alto que los 110px fijos anteriores (comparado contra la captura de la Task 33). "Cola multimedia" ya se ve como tira horizontal con 3 tarjetas completas visibles y una cuarta parcial al borde (scroll horizontal disponible). Nada cortado ni roto.
- **Ventana maximizada (1936×1048, resolución real del monitor del usuario):** `PlaylistItemsListBox` y el `TabControl` Biblioteca/Biblia crecieron sustancialmente y comparten el alto extra. "Cola multimedia" pasó a ocupar el ancho completo de la ventana (los mismos ~1900px que el resto del contenido), mostrando 4 tarjetas horizontales sin recorte. Confirmado con las dos pestañas (Biblioteca mostrando el grupo "Sin categoría" con "CAMINANDO YO VOY", Biblia con su combo/botón) — ninguna quedó rota por el reacomodo. La columna derecha (Actual/Siguiente, Fondo de video, Salidas, métricas) queda con espacio libre por debajo de "Copiar", pero es contenido de etiquetas sueltas, no una lista — no cumple el criterio de "lista con espacio desperdiciado" que motivó el bug original.

Capturas guardadas sólo en el directorio de scratchpad de la sesión (no en el repo): `mainwindow-default.png`, `mainwindow-maximized.png`.

## Concerns / pendientes

- No se tocó `BackgroundPlayer`, `BackgroundSlot`, `TransitionFrame` ni `StageOutputWindow` — confirmado por revisión del diff (sólo `MainWindow.xaml`).
- "Limpiar fondo" no se tocó en este cambio (era comportamiento de la Task 3, no de este layout) — sigue sin pausar el video.
- `EnsureColumn` no aplica a este cambio (sin esquema nuevo).
- Sin dependencias NuGet nuevas.
- La captura mostró un medio pre-existente del usuario en estado `Error` ("Easy Worship Backgroun...", archivo temporal no encontrado) — preexistente a esta sesión, no introducido por este cambio, no se investigó por estar fuera de alcance.
- Queda pendiente, igual que en la Task 33, que el usuario confirme con uso real en pantalla completa/proyección en vivo si el criterio visual de "tira horizontal" le resulta cómodo con muchos medios en cola (scroll horizontal en vez de vertical es un cambio de hábito de uso).

## Commits

Local, sin `push`:

```
fix: make the MainWindow layout scale correctly at any window size, including maximized
```

Incluye `src/Renuevo.Presenter/MainWindow.xaml`, los checkboxes marcados de la Task 6 en `docs/superpowers/plans/2026-07-29-ui-refresh.md`, y este reporte. Los cambios previos y ya presentes en `docs/superpowers/specs/2026-07-29-ui-refresh-design.md` (sección 8) y en el propio plan (texto de la Task 6) — el diagnóstico ya escrito antes de esta sesión — se incluyen en el mismo commit por ser la documentación que sustenta este fix, aún no commiteada.

## Estado final del repositorio

Confirmado con `git status --short` tras el commit: limpio, sin cambios sin commitear relacionados a esta tarea. Ningún `git push` ejecutado en esta sesión.
