# Task 35 — corregir el estilo de los botones deshabilitados en el tema oscuro

Fecha: 2026-07-30

Rama: `main` (repositorio principal).

Sigue a [task-34-report.md](task-34-report.md). Bug reportado por el usuario a partir de las capturas de la Task 34: los botones deshabilitados ("Abrir salidas", "Editar", "Agregar a la lista") se veían como recuadros blancos en blanco, sin texto legible, en vez de seguir el tema oscuro.

## Causa raíz

`Themes/DarkTheme.xaml`: el `Style TargetType="Button"` sólo fijaba `Background`/`Foreground`/`BorderBrush` con `Setter`s simples, sin `ControlTemplate` propio. El `ButtonChrome` del tema Aero2 por defecto de WPF no enruta esas propiedades para el estado visual deshabilitado — usa su propio gris claro del sistema operativo, igual que el bug ya documentado y corregido para `ComboBox` en la Task 1 (mismo comentario explicativo, mismo patrón de fix).

## Cambio

`Themes/DarkTheme.xaml`: el `Style TargetType="Button"` ganó un `ControlTemplate` propio (`Border` + `ContentPresenter`, mismo patrón mínimo que el resto del repo) para que `Background`/`Foreground` se apliquen siempre vía `TemplateBinding`, sin pasar por el chrome del sistema. El trigger `IsEnabled=False` ahora fija `Background="{StaticResource DividerBrush}"` (antes no tocaba el fondo) además del `Foreground` ya existente, para que se note visualmente como "apagado" sin perder legibilidad.

## Verificación

```
dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 124, Omitido: 0, Total: 124, Duración: 4 s

git diff --check → exit 0 (sólo aviso de normalización LF→CRLF, no error)
```

Sin test automatizado: es un `ControlTemplate`/recurso visual, sin lógica nueva (mismo precedente que el resto del tema oscuro).

## Prueba manual

Capturas reales (mismo script de PowerShell de la Task 34) en tamaño por defecto (900×820) y maximizado (1936×1048), contra la base real del usuario. Confirmado: "Abrir salidas", "Agregar a la lista" (Biblioteca y Biblia) y "Editar" ahora muestran fondo oscuro (`DividerBrush`) con texto gris legible (`TextSecondaryBrush`) cuando están deshabilitados, en vez del recuadro blanco sin texto. Botones habilitados (Blackout, Limpiar texto, Limpiar fondo, Subir/Bajar/Quitar/Cargar, etc.) sin cambios visuales.

## Concerns / pendientes

- No se tocó ningún otro control (`ComboBox` ya tenía su fix, `ListBox`/`TextBox`/`TabControl` no tienen el mismo problema porque su `ButtonChrome` por defecto sí enruta `Background` correctamente vía `Setter`).
- Ninguna dependencia NuGet nueva.

## Commits

Local, sin `push`: `fix: give Button a dark-themed ControlTemplate so the disabled visual state is legible`.

## Estado final del repositorio

`git status --short` limpio tras el commit. Ningún `git push` ejecutado en esta sesión.
