# Biblioteca multimedia y cola FFmpeg — plan 3B (perfiles y reproducción)

> **Para trabajadores agénticos:** SUB-SKILL OBLIGATORIA: usar `superpowers:executing-plans` para ejecutar este plan tarea por tarea. Aplicar `superpowers:test-driven-development` en cada cambio de comportamiento y `superpowers:verification-before-completion` antes de declarar terminada la etapa.

**Goal:** Perfiles "Bajo consumo" (variante 720p si existe) y "Alta calidad" (siempre el máster), generación de la variante 720p bajo demanda, y reemplazo de "Elegir MP4…" por reproducción directa desde la biblioteca ya normalizada.

**Depende de:** plan 3A implementado, verificado (build/test/manual) y commiteado — `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3a.md`. No arrancar este plan si 3A no está cerrada.

**Architecture:** Extiende `MediaLibrary`/`MediaNormalizationQueue` de 3A para el segundo tipo de job (`variant_720p`); `BackgroundPlayer`/`BackgroundSlot`/`TransitionFrame`/`PresentationSession` no cambian.

**Tech Stack:** igual que 3A, sin dependencias nuevas.

**Global Constraints:** las mismas de 3A, más: cambiar de perfil no dispara ninguna conversión sobre un máster ya construido, sólo decide qué ruta reproducir; "Alta calidad" siempre visible con su advertencia, sin diálogo interruptivo.

---

## Mapa de archivos

```text
src/Renuevo.Presenter/
├── Ffmpeg/
│   └── MediaNormalizationQueue.cs (modificar: soporta kind=variant_720p)
├── Library/
│   └── MediaLibrary.cs (modificar: EnqueueVariantJob, CompleteVariantJob, FailJob y RequeueInterruptedJob con parámetro kind)
├── MainWindow.xaml (modificar)
└── MainWindow.xaml.cs (modificar)
tests/Renuevo.Presenter.Tests/
├── Ffmpeg/MediaNormalizationQueueTests.cs (modificar/ampliar)
└── Library/MediaLibraryTests.cs (modificar/ampliar)
```

## Task 1: generar la variante 720p bajo demanda

**Archivos:** modificar `Library/MediaLibrary.cs`, `tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs`.

**Cambios de interfaz:**

```csharp
public MediaJobRecord EnqueueVariantJob(Guid mediaId); // crea ffmpeg_jobs kind=variant_720p state=queued; media.status=optimizing de inmediato (no espera a que el job arranque a correr)
public void CompleteVariantJob(Guid jobId, Guid mediaId, string variant720pPath); // job=done, media.variant_720p_path=variant720pPath, media.status=ready, limpia error_message
public void FailJob(Guid jobId, Guid mediaId, string kind, string errorMessage); // reemplaza la firma de 3A: si kind="master", media.status=failed; si kind="variant_720p", media.status vuelve a "ready" (el máster sigue usable) pero conserva error_message para mostrar por qué no hay 720p
public void RequeueInterruptedJob(Guid jobId, Guid mediaId, string kind); // reemplaza la firma de 3A: si kind="master", media.status vuelve a "pending" (comportamiento de 3A sin cambios); si kind="variant_720p", media.status vuelve a "ready" (el máster sigue usable, sólo se pierde el intento de 720p)
```

`FailJob` y `RequeueInterruptedJob` cambian de firma respecto a 3A (ambas agregan `kind` al final, mismo lugar que ya usa `MarkJobRunning` desde 3A) — el llamador (`MediaNormalizationQueue`, que siempre tiene el `MediaJobRecord` completo en memoria al procesar un job) ya conoce `job.Kind` en cada punto de llamada, así que no hace falta una consulta adicional. Actualizar ambos callers de 3A en la Task 2 de este plan.

- [ ] **RED 1:** `EnqueueVariantJobSetsOptimizingImmediately` — sobre un `MediaRecord` ya `ready` (simular con `Create` + `EnqueueJob("master")` + `MarkJobRunning` + `CompleteMasterJob`), llamar `EnqueueVariantJob` y confirmar `Find(mediaId)!.Status == "optimizing"` ANTES de que cualquier cola tome el job (es decir, sin llamar `MarkJobRunning` todavía) — refleja la sección 5.6 del diseño: el estado cambia al pedir el 720p, no al empezar a procesarlo.
- [ ] **GREEN 1:** implementar `EnqueueVariantJob` insertando el job y actualizando `media.status` en la misma operación.
- [ ] **RED 2:** `CompleteVariantJobSetsVariantPathAndKeepsMediaReady` — confirmar `Variant720pPath` seteado, `Status == "ready"`, `ErrorMessage == null`.
- [ ] **GREEN 2:** implementar.
- [ ] **RED 3:** `FailJobOnVariantRevertsToReadyButKeepsMasterUsable` — con `kind="variant_720p"`, confirmar `Status == "ready"` (no `"failed"`), `MasterPath` sigue intacto, `Variant720pPath` sigue `null`, `ErrorMessage` contiene el motivo.
- [ ] **GREEN 3:** implementar la rama `kind` en `FailJob`; actualizar la llamada existente de 3A (`kind="master"` explícito) para que siga compilando.
- [ ] **RED 4 (regresión):** re-ejecutar `FailJobSetsErrorOnJobAndMedia` de 3A con `kind="master"` explícito — debe seguir en verde sin cambios de comportamiento para ese caso.
- [ ] **RED 5:** `RequeueInterruptedJobOnVariantRevertsToReadyKeepingMaster` — con `kind="variant_720p"`, confirmar `Status == "ready"` (no `"pending"`), `MasterPath` intacto, job vuelve a `queued` sin incrementar `Attempts`.
- [ ] **GREEN 5:** implementar la rama `kind` en `RequeueInterruptedJob`; actualizar el caller existente de 3A (`kind="master"` explícito) para que siga compilando.
- [ ] **RED 6 (regresión):** re-ejecutar `RequeueInterruptedJobResetsWithoutIncrementingAttempts` de 3A con `kind="master"` explícito — debe seguir en verde sin cambios de comportamiento para ese caso.
- [ ] Suite completa + commit (`feat: generate the 720p variant on demand`).

## Task 2: la cola procesa ambos tipos de job

**Archivos:** modificar `Ffmpeg/MediaNormalizationQueue.cs`, `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs`.

- [ ] **RED 1:** `ProcessesVariantJobUsingMasterAsSource` — encolar un `variant_720p` job (vía `EnqueueVariantJob`) sobre un medio ya `ready` con `MasterPath` real; con `ffmpegExecutablePath`/`ffprobeExecutablePath` de prueba (mismo patrón que 3A Task 6), confirmar que el comando de FFmpeg usa `MasterPath` como entrada (no `tmp\{mediaId}\original.mp4`, que ya no existe para un medio ya normalizado) y que al terminar `Variant720pPath` queda seteado y `media.Status == "ready"`.
- [ ] **GREEN 1:** en el loop de la cola, ramificar por `job.Kind`: `master` usa `{mediaRootDirectory}\tmp\{mediaId}\original.mp4` como entrada (comportamiento de 3A, sin cambios) y `variant_720p` usa `media.MasterPath` como entrada, con destino `{mediaRootDirectory}\variant-720p\{mediaId}.mp4` vía el mismo patrón de temporal→probe→move atómico→limpieza. Argumentos de FFmpeg según la sección 8 del diseño (comando de escala 1280×720 a partir del máster).
- [ ] **RED 2:** `CancelsVariantJobImmediatelyWhenAnOutputOpens` — mismo test que 3A Task 6 RED 3 pero con un job `variant_720p`; confirmar que `media.Status` vuelve a `"ready"` (no `"pending"`, que sería incorrecto para un medio que ya tenía máster) tras la cancelación por apertura de salida.
- [ ] **GREEN 2:** en el `catch (OperationCanceledException)` de la cola, pasar `job.Kind` (ya disponible en el `MediaJobRecord` que la cola tiene en memoria) a `library.RequeueInterruptedJob(jobId, mediaId, job.Kind)`, firma ya definida en la Task 1 de este plan.
- [ ] Suite completa + commit (`feat: process both master and 720p jobs in the queue`).

## Task 3: perfiles de reproducción y advertencia de 1080p forzado

**Archivos:** modificar `MainWindow.xaml`, `MainWindow.xaml.cs`.

- [ ] Agregar selector de perfil (`RadioButton`/`CheckBox`, mismo estilo visual que `SmoothTransitionCheckBox` existente): "Bajo consumo" (default, `IsChecked=True`) / "Alta calidad", con una etiqueta estática junto al selector: "Alta calidad: fuera de garantía en el equipo mínimo" (siempre visible, no condicional, para que no aparezca/desaparezca y sea predecible).
- [ ] Método `ResolvePlaybackPath(MediaRecord media, bool lowPowerProfile)`:
  - Si `lowPowerProfile` y `media.Variant720pPath != null`: devuelve `Variant720pPath`.
  - Si `lowPowerProfile` y `media.Variant720pPath == null` y `media.Status == "optimizing"`: ya hay un job de 720p en curso para este medio (lo dejó así `EnqueueVariantJob` al encolarlo) — no volver a encolar; devuelve `MasterPath` para reproducir mientras tanto. Esto evita duplicar el job si el operador hace clic dos veces, sin necesitar una consulta nueva: el propio `media.Status` ya lo indica.
  - Si `lowPowerProfile` y `media.Variant720pPath == null` y `media.Status == "ready"` (nunca se pidió el 720p): llama `_mediaLibrary.EnqueueVariantJob(media.Id)` y devuelve `MasterPath` para reproducir mientras tanto.
  - Si no `lowPowerProfile`: siempre devuelve `MasterPath`, sin tocar ningún job.
- [ ] Prueba manual: con un medio que no tiene 720p, seleccionar "Bajo consumo" y reproducirlo — confirmar que reproduce el máster de inmediato (sin esperar), que el ítem pasa a "Optimizando" en la lista, y que una vez listo el 720p, seleccionar el mismo medio de nuevo reproduce la variante (verificable indirectamente por tamaño de archivo/bitrate, o agregando un log temporal de depuración que se retira antes del commit).
- [ ] Suite completa (sin nuevos tests automatizados en esta task más allá de los que ya cubren `EnqueueVariantJob`/`ResolvePlaybackPath` si se extrae como función pura testeable — si `ResolvePlaybackPath` no depende de UI, agregar un test unitario directo) + commit (`feat: add low-power and high-quality playback profiles`).

## Task 4: reemplazar "Elegir MP4…" por reproducción desde la biblioteca

**Archivos:** modificar `MainWindow.xaml`, `MainWindow.xaml.cs`.

- [ ] Quitar el botón "Elegir MP4…"/`OnSelectBackground` (ya no se usa: importar es "Importar medio…" de 3A, reproducir es esta task).
- [ ] En `MediaListBox` (activado en 3A Task 8), agregar doble clic o botón "Reproducir" sobre un ítem con `Status == "ready"` (deshabilitado para `pending`/`processing`/`failed`): resuelve la ruta con `ResolvePlaybackPath` (Task 3) y llama `output.BackgroundPlayer.PlayAsync`/`TransitionToAsync`, exactamente el mismo camino que hoy usa `OnSelectBackground` (mismo manejo de `_hasBackgroundPlayback`, cancelación de cambios en curso, mensajes de error) — no se duplica esa lógica, se reutiliza moviendo el cuerpo del método existente a un helper compartido si hace falta.
- [ ] Confirmar que `ConfigureBackgroundAudio`, mute, volumen, Compatible/Suave siguen funcionando exactamente igual (no dependen de dónde salió la ruta).
- [ ] Prueba manual completa: importar, esperar a "Listo", reproducir desde la biblioteca, cambiar de perfil en caliente, blackout, volumen, ambos modos de transición con dos medios distintos.
- [ ] Suite completa + build Release + commit (`feat: play background media from the library instead of a raw file picker`).

## Revisión independiente después de cada tarea

Igual que en 3A: RED/GREEN real, build Release + suite completa + `git diff --check`/`git status --short` con resultado exacto, commit local sin `push`, después de cada task.

## Pruebas manuales y gate físico

Al cerrar la Task 4 de este plan, 3A+3B quedan funcionalmente completas y verificadas en un equipo de desarrollo Windows. **No declarar esto listo para uso en vivo.** El siguiente paso de producto (fuera de este plan) es extender `docs/testing/n3060-prototype-acceptance.md` con los criterios de la sección 16 del diseño (rendimiento del perfil Bajo consumo con el pipeline integrado, tiempo de conversión aceptable en el Celeron N3060) y ejecutar esa prueba física antes de cualquier afirmación de aprobación para uso en vivo.

## Revisión obligatoria antes de ejecutar

- [ ] Confirmar que 3A está cerrada (build/test/manual verificados, commits locales) antes de tocar código de este plan.
- [ ] Confirmar que cambiar de perfil no dispara ninguna conversión sobre un máster ya construido.
- [ ] Confirmar que "Alta calidad" muestra su advertencia siempre, sin diálogo interruptivo.
- [ ] Confirmar que `BackgroundPlayer`/`BackgroundSlot`/`TransitionFrame`/`PresentationSession` no se modificaron.
- [ ] Confirmar que no queda ningún camino de UI que reproduzca un archivo crudo sin pasar por la biblioteca normalizada.
- [ ] Confirmar que todos los commits son locales y no hay `push`.
