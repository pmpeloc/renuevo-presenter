# Task 36 — corregir el estilo de las pestañas (TabItem) en el tema oscuro

Fecha: 2026-07-30

Rama: `main` (repositorio principal).

Sigue a [task-35-report.md](task-35-report.md). Bug reportado por el usuario a partir de capturas reales de su propia sesión: las pestañas "Biblioteca"/"Biblia" no mostraban su nombre con claridad, y al pasar el mouse por encima ("hover") tampoco se veía el nombre.

## Causa raíz

Mismo patrón que las Tasks 1 (`ComboBox`) y 35 (`Button`): `Style TargetType="TabItem"` en `Themes/DarkTheme.xaml` sólo fijaba `Background`/`Foreground` con `Setter`s simples y un `Trigger` para `IsSelected`, sin `ControlTemplate` propio. El chrome Aero2 por defecto de `TabItem` no enruta esas propiedades para ciertas combinaciones de estado visual (en particular, la pestaña seleccionada bajo el mouse) — deja pasar su propio "hot"/"active" chrome claro del sistema, produciendo una pestaña en blanco sin texto legible.

## Cambio

`Themes/DarkTheme.xaml`: el `Style TargetType="TabItem"` ganó un `ControlTemplate` propio (`Border` nombrado + `ContentPresenter` para el header, `TextBlock.Foreground` adjunta para que el texto herede el color correcto sin envolver manualmente el header en un `TextBlock`). Triggers explícitos en el template: `IsMouseOver` (fondo `DividerBrush`) y `IsSelected` (fondo `AccentBrush`, texto blanco) — declarados en ese orden para que "seleccionado" gane sobre "hover" cuando ambos aplican a la vez, igual que antes.

## Verificación

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 124, Omitido: 0, Total: 124, Duración: 4 s

git diff --check → exit 0 (sólo aviso de normalización LF→CRLF, no error)
```

Sin test automatizado: `ControlTemplate`/recurso visual, sin lógica nueva (mismo precedente que el resto del tema oscuro).

## Prueba manual

Capturas reales contra la base del usuario, en tamaño por defecto y maximizado. Durante esta verificación, el helper de captura basado en `SetForegroundWindow` + `CopyFromScreen` (usado en las Tasks 34/35) resultó no confiable esta sesión — el foco real de pantalla quedó en otra aplicación del escritorio del usuario en dos corridas seguidas, capturando esa otra ventana en vez de la app. Lo reemplacé por `PrintWindow` (con `PW_RENDERFULLCONTENT` para contenido compuesto por DirectX, como usa WPF) sobre el handle de la ventana directamente, que no depende de tener foco real ni de que la ventana esté al frente — confirmado estable en corridas repetidas. Para probar específicamente el hover sin depender del cursor real del sistema (que tampoco se puede mover de forma confiable sin foco), se envió un `WM_MOUSEMOVE` sintético vía `SendMessage` sobre la pestaña "Biblioteca" (seleccionada por defecto).

Confirmado: "Biblioteca" (seleccionada) se ve en azul (`AccentBrush`) con texto blanco legible tanto en reposo como bajo el mouse; "Biblia" (no seleccionada) se ve con fondo oscuro y texto gris/blanco legible. Ninguna combinación mostró el recuadro en blanco sin texto que reportó el usuario.

## Concerns / pendientes

- El `WM_MOUSEMOVE` sintético puede no reproducir el 100% del pipeline de hit-testing de entrada de WPF (que además escucha mensajes crudos de Win32 vía `HwndSource`); no es una prueba perfectamente fiel al hover real del usuario. La confianza en el fix viene principalmente de que el `ControlTemplate` nuevo reemplaza por completo el chrome de Aero2 para *todas* las combinaciones de estado (no sólo la que se pudo reproducir sintéticamente), eliminando la causa raíz de forma estructural, no puntual.
- El script de captura (`capture-mainwindow.ps1`, guardado en el scratchpad de la sesión, no en el repo) quedó actualizado con el método `PrintWindow`; si una sesión futura retoma pruebas visuales de este tipo, preferir ese método sobre `SetForegroundWindow`/`CopyFromScreen`.
- Ninguna dependencia NuGet nueva.

## Commits

Local, sin `push`: `fix: give TabItem a dark-themed ControlTemplate so tab names stay legible, including on hover`.

## Estado final del repositorio

`git status --short` limpio tras el commit. Ningún `git push` ejecutado en esta sesión.
