# Task 4 (stage 3B): reproducir fondo desde la biblioteca en vez de "Elegir MP4…"

## Qué se implementó

### XAML (`MainWindow.xaml`)

- Se quitó el `Button` "Elegir MP4…" (`Click="OnSelectBackground"`) y el `TextBlock`
  `BackgroundFileText` de la sección "Fondo de video". El `WrapPanel` de esa sección ahora
  contiene únicamente `SmoothTransitionCheckBox` (se le quitó el `Margin="12,0,0,0"` que
  compensaba estar al lado del botón eliminado, ahora es el único hijo).
- En el `DataTemplate` de `MediaListBox` (activado en 3A Task 8), se agregó un botón
  "Reproducir" al lado del ya existente "Reintentar", con el mismo patrón (`Tag="{Binding
  Record.Id}"`, `Padding="8,4"`, `HorizontalAlignment="Left"`): visible solo cuando
  `PlayVisibility` es `Visible` (nueva propiedad calculada, ver abajo). Se eligió un botón
  por ítem — no doble clic sobre el `ListBox` — porque el requisito "habilitado solo para
  `Status == "ready"`" ya tenía un patrón establecido exacto en este mismo `DataTemplate`
  (`RetryVisibility` condicionando el botón "Reintentar" por estado), y replicarlo para
  "Reproducir" evita tener que leer el estado dentro del handler para decidir si ignorar el
  clic (como sí haría un doble clic sobre toda la fila, patrón usado en
  `PlaylistItemsListBox` donde no existe esa restricción de estado por ítem).

### `MainWindow.xaml.cs`

- **Extracción del helper compartido:** el cuerpo de `OnSelectBackground` (todo lo posterior
  a resolver el `Uri` — cancelación de cambios en curso, `_hasBackgroundPlayback`,
  `ConfigureBackgroundAudio()`, la rama `TransitionToAsync`/`PlayAsync`, el `try/catch/finally`
  exacto con `OperationCanceledException` y el `MessageBox` de error) se movió, sin modificar
  una sola línea de esa lógica, a un nuevo método de instancia:

  ```csharp
  private async Task PlayBackgroundMediaAsync(string filePath)
  ```

  Recibe la ruta de archivo ya resuelta en vez de leerla de un `OpenFileDialog`. La única
  diferencia funcional respecto al original: donde antes, si `_publicOutput is null`, se
  anexaba texto a `BackgroundFileText` ("(abra las salidas para reproducir)"), ahora —al no
  existir ya ese `TextBlock`— simplemente hace `FocusOperatorSurface(); return;` sin diálogo
  adicional (no se agregó ningún `MessageBox` nuevo no pedido por el brief).

- **`OnSelectBackground` fue eliminado por completo**, reemplazado por:

  ```csharp
  private async void OnPlayMedia(object sender, RoutedEventArgs e)
  {
      if (sender is System.Windows.Controls.Button { Tag: Guid mediaId } &&
          _mediaLibrary.Find(mediaId) is { Status: "ready" } media)
      {
          var lowPowerProfile = LowPowerProfileRadioButton.IsChecked == true;
          if (ResolvePlaybackPath(media, lowPowerProfile, _mediaLibrary) is { } path)
          {
              await PlayBackgroundMediaAsync(path);
              return;
          }
      }

      FocusOperatorSurface();
  }
  ```

  Reproduce el flujo pedido: toma el `MediaRecord` actual desde `_mediaLibrary.Find` (no del
  binding cacheado del `ListBox`, para no reproducir con un estado stale), verifica
  `Status == "ready"` como gate explícito (además del `PlayVisibility` en XAML, que ya oculta
  el botón para no-`ready`, esto es defensa en profundidad por si el estado cambió entre el
  render y el clic), lee el perfil activo de `LowPowerProfileRadioButton.IsChecked`, llama
  `ResolvePlaybackPath` (Task 3, sin tocar su implementación) y delega en el helper compartido.

- **`MediaListItem`** (record privado) y **`ToMediaListItem`** ganaron un campo
  `Visibility PlayVisibility`, calculado igual que `RetryVisibility` pero para
  `Status == "ready"`.

## Verificación de suite completa

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
→ Compilación correcta. 0 Advertencia(s), 0 Errores.

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
```
→ `Correctas! - Con error: 0, Superado: 101, Omitido: 0, Total: 101, Duración: 3 s`
(los mismos 101 de antes de esta tarea — no se agregaron tests nuevos porque esta task es
UI wiring puro sobre un método (`ResolvePlaybackPath`) ya cubierto en Task 3 y sobre lógica de
transición (`PlayBackgroundMediaAsync`) que depende de `PublicOutputWindow`/`BackgroundPlayer`
reales, exactamente igual de no-instanciable en test unitario que ya era `OnSelectBackground`
antes de esta tarea; no hay ningún test previo de esa ruta para regresionar).

## `git diff --check` / `git status --short`

`git diff --check` no reportó nada (sin problemas de whitespace).

`git status --short` antes del commit:
```
 M src/Renuevo.Presenter/MainWindow.xaml
 M src/Renuevo.Presenter/MainWindow.xaml.cs
```

Después del commit: árbol limpio.

## Prueba manual

**No fue posible ejecutar la prueba manual interactiva completa** descrita en el brief
(importar, esperar "Listo", reproducir desde la biblioteca, cambiar de perfil en caliente,
blackout, volumen, ambos modos de transición con dos medios distintos). Este es un entorno CLI
no interactivo, sin sesión gráfica ni pantallas reales — no se puede interactuar con una
ventana WPF aquí. Lo digo explícitamente en vez de fabricar un resultado.

Como verificación mínima, confirmé que `dotnet run` no falla al arrancar:

```
timeout 12 dotnet run --project src/Renuevo.Presenter/Renuevo.Presenter.csproj --configuration Release --no-build
```
→ código de salida 124 (matado por el `timeout` tras 12s, sin ninguna excepción ni salida de
error en stdout/stderr) — consistente con que el proceso arrancó y quedó corriendo normalmente
(ventana WPF abierta con el message loop activo) en vez de terminar con un crash. Confirmé con
`tasklist`/`Get-Process` que no quedó ningún proceso `dotnet`/`Renuevo.Presenter` residual tras
el `timeout`.

## Archivos modificados

- `src/Renuevo.Presenter/MainWindow.xaml` — quita botón "Elegir MP4…" y `BackgroundFileText`;
  agrega botón "Reproducir" condicional en el `DataTemplate` de `MediaListBox`.
- `src/Renuevo.Presenter/MainWindow.xaml.cs` — quita `OnSelectBackground`; agrega
  `PlayBackgroundMediaAsync` (helper extraído, misma lógica) y `OnPlayMedia` (nuevo handler);
  agrega `PlayVisibility` a `MediaListItem`/`ToMediaListItem`.

## Commit

`7a29f4f` — `feat: play background media from the library instead of a raw file picker` (rama
`stage3b-playback-profiles`, worktree `C:\Users\pmpel\projects\renuevo-presenter-stage3b`).
**Local únicamente, no se hizo `git push`.**

## Auto-revisión

- **Completitud:** `grep -rn "OnSelectBackground\|BackgroundFileText\|Elegir MP4" src/ tests/`
  no encontró ninguna coincidencia — no queda ninguna referencia al método, al `TextBlock` ni
  al texto del botón eliminados en código fuente ni en tests (sí quedan menciones en
  `docs/superpowers/plans/*.md` y `specs/*.md`, que son historial de diseño, no código; no se
  tocaron esos documentos, coherente con "no reestructuración no solicitada").
- **Disciplina:** `git diff HEAD~1 HEAD -- .../BackgroundPlayer.cs .../BackgroundSlot.cs
  .../TransitionFrame.xaml.cs .../Presentation/PresentationSession.cs` no produjo ningún
  output — esos cuatro archivos no se tocaron. El cuerpo de `PlayBackgroundMediaAsync` es
  textualmente idéntico al de `OnSelectBackground` a partir de la cancelación del cambio en
  curso (cancelación, `_hasBackgroundPlayback`, `ConfigureBackgroundAudio()`, rama
  `TransitionToAsync`/`PlayAsync` con los mismos `TimeSpan` de 400/800ms según modo, el
  `try/catch (OperationCanceledException) when (...)` y el `MessageBox` de error) — solo cambió
  de dónde sale `filePath`/`source`. Mute, volumen y ambos modos de transición
  (`SmoothTransitionCheckBox`) no requirieron ningún cambio de lógica.
- **Corrección:** la acción "Reproducir" está deshabilitada/no disponible para medios
  `pending`/`processing`/`failed` en dos capas: (1) `PlayVisibility` en XAML oculta el botón
  para todo `Status != "ready"`; (2) `OnPlayMedia` vuelve a comprobar `Status: "ready"` contra
  el `MediaRecord` fresco de `_mediaLibrary.Find` antes de reproducir, así que un clic en un
  estado stale (p.ej. el ítem pasó a `processing` entre el render del `ListBox` y el clic) no
  dispara reproducción. La cancelación de cambio en curso y el diálogo de error de
  `PlayBackgroundMediaAsync` son el mismo código que tenía `OnSelectBackground`, sin cambios de
  comportamiento.
- **Confirmación final (gate del plan):** no queda ningún camino de UI que reproduzca un
  archivo crudo sin pasar por la biblioteca normalizada. El único `OpenFileDialog` restante en
  `MainWindow.xaml.cs` es el de `OnImportMedia`, que alimenta `MediaImporter.ImportAsync` (la
  ruta de importación normalizada de 3A), no reproducción directa. `grep -rn "OpenFileDialog"
  src/Renuevo.Presenter/*.cs` devuelve exactamente esa única coincidencia.

## Concerns / pendientes

- Prueba manual interactiva completa pendiente por naturaleza del entorno (no bloqueante para
  cerrar esta tarea a nivel de código; ver sección "Prueba manual"). Según el brief, al cerrar
  esta Task 4, 3A+3B quedan funcionalmente completas mas **no** listas para uso en vivo — el
  gate físico N3060 (sección 16 del diseño, rendimiento del perfil Bajo consumo con el pipeline
  integrado) sigue pendiente y es explícitamente un paso posterior fuera de este plan.
- Al eliminar `BackgroundFileText`, el caso "usuario intenta reproducir sin salidas abiertas" ya
  no tiene ninguna señal visual en la UI (antes mostraba "(abra las salidas para reproducir)"
  junto al nombre del archivo); ahora simplemente no ocurre nada visible. No agregué un
  `MessageBox` nuevo para este caso porque el brief no lo pidió explícitamente y hubiera sido
  una decisión de UX no solicitada; lo señalo por si se quiere una señal explícita en una
  iteración futura.

## Fix: silent no-op on closed outputs (post-review)

Un reviewer marcó como "Important" el concern señalado arriba: `PlayBackgroundMediaAsync`
hacía `FocusOperatorSurface(); return;` sin ningún diálogo cuando `_publicOutput is null`,
dejando al operador sin ninguna señal visible al intentar reproducir con las salidas cerradas
—inconsistente con el resto del archivo, donde todo camino de fallo (`ShowOutputError`,
`ShowBibleError`, `ShowPlaylistItemError`, el diálogo de fallo de importación en
`OnImportMedia`, y el propio `catch` genérico unas líneas más abajo en este mismo método)
muestra un `MessageBox`.

### Cambio

En `src/Renuevo.Presenter/MainWindow.xaml.cs`, dentro de `PlayBackgroundMediaAsync`, se agregó
un `MessageBox.Show` antes de `FocusOperatorSurface(); return;` en la rama `_publicOutput is
null`:

```csharp
if (_publicOutput is null)
{
    System.Windows.MessageBox.Show(
        this,
        "Abra las salidas para reproducir.",
        "Salidas cerradas",
        MessageBoxButton.OK,
        MessageBoxImage.Warning);
    FocusOperatorSurface();
    return;
}
```

Se usó `MessageBoxImage.Warning` (no `.Error`) porque "las salidas no están abiertas" no es un
error del sistema sino una acción pendiente del operador — mismo criterio que
`ShowPlaylistItemError`, que también usa `.Warning`. El mensaje sigue el tono corto en español
del resto del archivo y recupera la idea del texto original que existía antes del refactor de
Task 4 ("abra las salidas para reproducir"), ahora como diálogo en vez de texto anexado a un
`TextBlock` que ya no existe.

No se tocó ninguna otra lógica del método (cancelación, `ConfigureBackgroundAudio`,
`TransitionToAsync`/`PlayAsync`, el `catch` genérico).

### Verificación

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
→ Compilación correcta. 0 Advertencia(s), 0 Errores.

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
```
→ `Correctas! - Con error: 0, Superado: 101, Omitido: 0, Total: 101, Duración: 3 s` (mismos 101
de antes; no se agregaron tests automatizados porque este método sigue dependiendo de
`PublicOutputWindow`/`BackgroundPlayer` reales, no instanciables en test unitario — mismo motivo
documentado en la sección de verificación de Task 4 arriba; cambio de UI puro, sin lógica nueva
testeable).

`git diff --check`: sin problemas de whitespace.

`git status --short` antes del commit:
```
 M src/Renuevo.Presenter/MainWindow.xaml.cs
```
Después del commit: árbol limpio (solo queda este archivo de reporte sin trackear, que el
controlador agrega/commitea aparte).

### Commit

`6b14888` — `fix: show feedback when playing background media with outputs closed` (rama
`stage3b-playback-profiles`, worktree `C:\Users\pmpel\projects\renuevo-presenter-stage3b`).
**Local únicamente, no se hizo `git push`.**

### Concerns / pendientes

Ninguno nuevo. El concern original queda resuelto.
