# Task 3 (stage 3B): selector de perfil de reproducción y `ResolvePlaybackPath`

## Qué se implementó

### XAML (`MainWindow.xaml`)

En la sección "Cola multimedia" del panel derecho, justo debajo del botón "Importar medio…" y
antes de `MediaListBox` (el selector gobierna la reproducción de esa misma lista, según indicaba
el contexto de la tarea):

- Un `WrapPanel` con dos `RadioButton` mutuamente excluyentes (`GroupName="PlaybackProfile"`):
  `LowPowerProfileRadioButton` ("Bajo consumo", `IsChecked="True"` por defecto) y
  `HighQualityProfileRadioButton` ("Alta calidad"). Se eligieron `RadioButton`s en vez de un solo
  `CheckBox` porque los dos estados tienen etiquetas de texto distintas ("Bajo consumo"/"Alta
  calidad"), no una negación implícita, y así queda más legible sin depender de leer el estado
  invertido de un único control. Estilo (`VerticalAlignment="Center"`, `Margin="12,0,0,0"` en el
  segundo elemento) calcado del patrón ya usado por `SmoothTransitionCheckBox` en el `WrapPanel`
  de "Fondo de video".
- Un `TextBlock` estático "Alta calidad: fuera de garantía en el equipo mínimo"
  (`Foreground="#666666"`, mismo tono que otros textos secundarios del archivo, p.ej.
  `BackgroundFileText`), sin ningún binding de `Visibility` — siempre visible, no condicional a
  qué perfil esté seleccionado, tal como exige el brief.

### `ResolvePlaybackPath` (`MainWindow.xaml.cs`)

```csharp
internal static string? ResolvePlaybackPath(MediaRecord media, bool lowPowerProfile, MediaLibrary mediaLibrary)
{
    if (!lowPowerProfile) return media.MasterPath;
    if (media.Variant720pPath is not null) return media.Variant720pPath;
    if (media.Status == "ready") mediaLibrary.EnqueueVariantJob(media.Id);
    return media.MasterPath;
}
```

Implementa las 4 ramas exactas del brief:

1. `lowPowerProfile` y `Variant720pPath != null` → `Variant720pPath`.
2. `lowPowerProfile`, `Variant720pPath == null`, `Status == "optimizing"` → no vuelve a encolar
   (la condición `Status == "ready"` no se cumple), devuelve `MasterPath`.
3. `lowPowerProfile`, `Variant720pPath == null`, `Status == "ready"` → llama
   `mediaLibrary.EnqueueVariantJob(media.Id)` y devuelve `MasterPath`.
4. `!lowPowerProfile` → siempre `MasterPath`, sin tocar ningún job (primer `if`, cortocircuita
   antes de mirar `Variant720pPath`/`Status`).

No se agregó ninguna consulta nueva para detectar "job ya en curso": se lee directamente
`media.Status`, que `EnqueueVariantJob` ya deja en `"optimizing"` (Task 1, verificado en
`MediaLibrary.cs` línea 148 y en el test `EnqueueVariantJobSetsOptimizingImmediately`).

## Cómo se hizo testeable sin instanciar `MainWindow`

`MainWindow` no es instanciable en un test unitario: su constructor castea
`System.Windows.Application.Current` a `App` y lee de ahí `Session`/`SongLibrary`/etc. — sin un
`App` real corriendo (que a su vez requiere `OnStartup`, hilo STA, etc.) esto falla de inmediato.
No hay ningún test existente en el repo que instancie una `Window` de WPF; el patrón establecido
(`Ffmpeg/ProcessRunner.cs`) es exponer lógica pura como métodos `internal static` cubiertos por el
`[assembly: InternalsVisibleTo("Renuevo.Presenter.Tests")]` ya declarado ahí (es un atributo de
ensamblado, no hace falta repetirlo por archivo).

Seguí ese mismo patrón: `ResolvePlaybackPath` es `internal static`, no depende de ningún campo de
instancia ni de UI — recibe `MediaLibrary` explícitamente como tercer parámetro en vez de leer el
campo privado `_mediaLibrary` de la instancia. Esto difiere levemente de la firma de 2 parámetros
mencionada en el brief (`ResolvePlaybackPath(MediaRecord media, bool lowPowerProfile)`), pero es
la única forma de que el método sea 100% puro y comprobable sin construir una `Window`; cuando la
Task 4 la llame desde código de instancia, el call site será simplemente
`ResolvePlaybackPath(media, lowPowerProfile, _mediaLibrary)`. No agregué ninguna interfaz,
wrapper ni capa extra — es el mismo método, con un parámetro explícito en vez de un campo
implícito.

## Evidencia TDD

### RED

Se escribió primero `tests/Renuevo.Presenter.Tests/MainWindowResolvePlaybackPathTests.cs` (4
tests, uno por rama, contra `MediaLibrary`/`LibraryDatabase` reales, sin mocks, mismo estilo que
`MediaLibraryTests.cs`) referenciando `MainWindow.ResolvePlaybackPath`, que todavía no existía.

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```

Falla por la razón esperada (error de compilación, el método no existe):

```
...MainWindowResolvePlaybackPathTests.cs(45,31): error CS0117: 'MainWindow' no contiene una definición para 'ResolvePlaybackPath'
...MainWindowResolvePlaybackPathTests.cs(58,31): error CS0117: 'MainWindow' no contiene una definición para 'ResolvePlaybackPath'
...MainWindowResolvePlaybackPathTests.cs(77,31): error CS0117: 'MainWindow' no contiene una definición para 'ResolvePlaybackPath'
...MainWindowResolvePlaybackPathTests.cs(89,31): error CS0117: 'MainWindow' no contiene una definición para 'ResolvePlaybackPath'
ERROR al compilar. 0 Advertencia(s), 4 Errores
```

### GREEN

Tras implementar el método:

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
→ Compilación correcta. 0 Advertencia(s), 0 Errores.

Los 4 tests (uno por rama):

- `LowPowerWithExistingVariantReturnsVariantPath` — rama 1.
- `LowPowerWithoutVariantAndJobAlreadyOptimizingDoesNotEnqueueAgainAndReturnsMaster` — rama 2
  (verifica además, con `COUNT(*)` directo sobre `ffmpeg_jobs`, que sigue habiendo exactamente 1
  job `variant_720p`, es decir que no se duplicó).
- `LowPowerWithoutVariantAndMediaReadyEnqueuesVariantJobAndReturnsMaster` — rama 3 (verifica que
  `media.Status` pasa a `"optimizing"` tras la llamada).
- `HighQualityAlwaysReturnsMasterWithoutTouchingAnyJob` — rama 4 (verifica que `media.Status`
  permanece `"ready"`, es decir que no se tocó ningún job).

## Verificación de suite completa

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
```
→ Compilación correcta. 0 Advertencia(s), 0 Errores.

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
```
→ `Correctas! - Con error: 0, Superado: 101, Omitido: 0, Total: 101, Duración: 3 s`
(97 preexistentes + 4 nuevos de `ResolvePlaybackPath`).

## `git diff --check` / `git status --short`

`git diff --check` no reportó nada (sin problemas de whitespace).

`git status --short` antes del commit:
```
 M src/Renuevo.Presenter/MainWindow.xaml
 M src/Renuevo.Presenter/MainWindow.xaml.cs
?? tests/Renuevo.Presenter.Tests/MainWindowResolvePlaybackPathTests.cs
```

## Prueba manual

**No fue posible ejecutar la prueba manual interactiva descrita en el brief** (seleccionar "Bajo
consumo", reproducir un medio sin 720p, confirmar reproducción inmediata del máster, el ítem
pasando a "Optimizando" en la lista, y que al terminar el job la misma selección reproduzca la
variante). Este es un entorno CLI no interactivo sin sesión gráfica ni binarios reales de FFmpeg
disponibles para un flujo end-to-end; no se puede interactuar con una ventana WPF aquí. Lo digo
explícitamente en vez de fabricar un resultado.

Como verificación mínima indicada en el punto 9 del encargo, confirmé que `dotnet run` no falla al
arrancar:

```
timeout 15 dotnet run --project src/Renuevo.Presenter/Renuevo.Presenter.csproj --configuration Release --no-build
```
→ código de salida 124 (matado por el timeout tras 15s, sin ninguna excepción ni salida de error
en stdout/stderr) — consistente con que el proceso arrancó y quedó corriendo normalmente (una app
WPF con ventana abierta) en vez de terminar con un crash. No quedó ningún proceso `dotnet`/
`Renuevo.Presenter` residual tras el `timeout`.

Esta tarea, de todos modos, no depende de esa prueba manual para estar completa: el brief no pide
wiring de reproducción real en este punto (eso es explícitamente la Task 4), así que no hay
ningún camino de código nuevo que dispare reproducción real para poder probar manualmente todavía.

## Archivos modificados

- `src/Renuevo.Presenter/MainWindow.xaml` — selector de perfil + advertencia estática.
- `src/Renuevo.Presenter/MainWindow.xaml.cs` — método `ResolvePlaybackPath`.
- `tests/Renuevo.Presenter.Tests/MainWindowResolvePlaybackPathTests.cs` (nuevo) — 4 tests, uno por
  rama.

## Commit

`16668a5` — `feat: add low-power and high-quality playback profiles` (rama
`stage3b-playback-profiles`, worktree `C:\Users\pmpel\projects\renuevo-presenter-stage3b`).
**Local únicamente, no se hizo `git push`.**

## Auto-revisión

- **Completitud:** selector presente (2 `RadioButton`s + advertencia estática siempre visible,
  sin `Visibility` binding); `ResolvePlaybackPath` implementa las 4 ramas exactas del brief.
- **Disciplina:** `git diff -- src/Renuevo.Presenter/MainWindow.xaml.cs | grep -i
  "BackgroundPlayer\|OnSelectBackground"` no encontró coincidencias — confirmado que no se agregó
  ninguna llamada a `BackgroundPlayer`/`TransitionToAsync`/`PlayAsync` y que `OnSelectBackground`
  no fue tocado en este diff. Tampoco se tocó `BackgroundSlot`/`TransitionFrame`/
  `PresentationSession`. No se agregaron dependencias, interfaces, factories, DI ni capas nuevas.
- **Testing:** los 4 tests nuevos usan `MediaLibrary`/`LibraryDatabase` reales (SQLite real, sin
  mocks/stubs), construyendo el `MediaRecord` a través del flujo real
  (`Create`→`EnqueueJob`→`MarkJobRunning`→`CompleteMasterJob`[→`EnqueueVariantJob`→...]) en vez de
  fabricar un `MediaRecord` a mano con valores inventados, así que cada rama se ejercita con el
  estado que `MediaLibrary` realmente produce.

## Concerns / pendientes

- La firma de `ResolvePlaybackPath` tiene 3 parámetros (`MediaRecord`, `bool`, `MediaLibrary`) en
  vez de los 2 literales del brief (`MediaRecord`, `bool`, leyendo `_mediaLibrary` de instancia).
  Está documentado arriba en la sección "Cómo se hizo testeable" — es la única forma de que el
  método sea puro y comprobable sin instanciar `MainWindow`; la Task 4 puede llamarlo pasando
  `_mediaLibrary` sin fricción adicional.
- Prueba manual interactiva pendiente por naturaleza del entorno (no bloqueante para esta tarea,
  ver sección "Prueba manual").
