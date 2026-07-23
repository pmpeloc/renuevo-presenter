# Prompt de handoff para Claude Code — etapa 3B (perfiles y reproducción)

> Prompt autocontenido para pegar en Claude Code (local, con SDK real). Podés borrarlo o dejarlo como referencia una vez que 3B esté cerrada.

---

Quiero que implementes el plan 3B de Renuevo Presenter (perfiles de reproducción y generación bajo demanda de la variante 720p) desde el estado actual del repositorio local.

## Primer paso obligatorio — leer antes de tocar nada

1. `C:\Users\pmpel\projects\renuevo-presenter\CLAUDE.md` completo.
2. `docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md` completo, **incluida la corrección de la sección 8 fechada 2026-07-23** (el comando de máster ya tiene `-b:v 6M`; el de la variante 720p que vas a implementar ahora debe llevar `-b:v 3M`, ya está en el texto del comando, no lo saques).
3. `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3b.md` completo (las 4 tasks que vas a ejecutar).
4. `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3a.md` (para entender qué ya existe y sobre qué construís).
5. Código real de punta a punta antes de escribir nada: `src/Renuevo.Presenter/Library/MediaLibrary.cs`, `src/Renuevo.Presenter/Ffmpeg/MediaNormalizationQueue.cs` (prestá atención a `BuildMasterArguments`, que es `internal static` desde el fix de bitrate — `BuildVariantArguments` que vas a crear en la Task 2 debería seguir el mismo patrón), `src/Renuevo.Presenter/MainWindow.xaml` y `MainWindow.xaml.cs` completos (en particular el botón "Elegir MP4…"/`OnSelectBackground`, el bloque "Cola multimedia" activado en 3A, y `SmoothTransitionCheckBox` como referencia de estilo para el nuevo selector de perfil).

## Verificar el estado real antes de implementar

```powershell
git status --short
git branch -vv
git log -6 --oneline --decorate
```

Estado esperado: rama `main`, HEAD en `97f8ae5 docs: report the master bitrate fix`, con `846d7b2 fix: set explicit master bitrate for h264_mf normalization` y `e8dca4b docs: fix missing FFmpeg bitrate in the media library design (section 8)` debajo, y más abajo `6b31bfe docs: close out stage 3A (media library and FFmpeg queue, plan 3A)`. Working tree limpio. Si algo no coincide, parar y decírmelo.

Contexto de por qué hay commits de "fix" encima del cierre de 3A: la prueba manual de 3A encontró que los másters generados quedaban en ~250 kbps (sin bitrate explícito, `h264_mf` cae a un default muy bajo) — visible como bloques de compresión y movimiento "lento". Ya está corregido y verificado con una reimportación real. No es algo que tengas que volver a tocar en 3A; sólo tené en cuenta que la variante 720p que vas a agregar ahora necesita su propio `-b:v 3M` desde el principio (ya está en el plan y la especificación).

## Aislamiento de trabajo

Worktree o rama aislada nueva para esta etapa (por ejemplo `git worktree add ../renuevo-presenter-stage3b -b stage3b-playback-profiles`). Commits locales únicamente, sin `push`.

## Alcance de esta sesión: sólo el plan 3B

Ejecutá **únicamente** `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3b.md`, Tasks 1 a 4, en orden:

1. Generar la variante 720p bajo demanda (`MediaLibrary.EnqueueVariantJob`/`CompleteVariantJob`/`FailJob` y `RequeueInterruptedJob` con parámetro `kind`).
2. La cola procesa ambos tipos de job (`MediaNormalizationQueue` ramifica por `job.Kind`).
3. Perfiles de reproducción Bajo consumo/Alta calidad con advertencia estática.
4. Reemplazar "Elegir MP4…" por reproducción desde la biblioteca.

No agregues nada fuera de estas 4 tasks. Si en el camino ves algo de la etapa 4 (editor LAN) o posterior, no lo toques.

## Ejecución de cada task

Mismo procedimiento que usaste en 3A:

1. RED real por cada paso del plan (mensaje de error real registrado, no "no compila" genérico).
2. GREEN mínimo.
3. Al cerrar cada task completa:
   ```powershell
   dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
   dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
   git diff --check
   git status --short
   ```
4. Commit local exclusivo de esa task.
5. Revisión independiente (vos mismo con otra pasada, o un subagente): confirmar que cambiar de perfil no dispara ninguna conversión sobre un máster ya construido; que "Alta calidad" muestra su advertencia siempre, sin diálogo interruptivo; que `BackgroundPlayer`/`BackgroundSlot`/`TransitionFrame`/`PresentationSession` no se tocaron; que no queda ningún camino de UI que reproduzca un archivo crudo sin pasar por la biblioteca normalizada.
6. Reporte en `.superpowers/sdd/task-N-report.md`, continuando la numeración existente (el último reporte es `task-23-report.md`; empezá en `task-24-report.md`).

## Dónde detenerte y preguntarme

Igual que en 3A: ambigüedad real de diseño, algo que sólo se verifica con una prueba física en el N3060, una dependencia externa no aprobada, o cualquier contradicción entre el plan y la especificación. No declares nada "terminado" sin verificación fresca. No afirmes que la etapa 3 (3A+3B) está lista para uso en vivo: la aceptación física N3060 sigue pendiente y no se toca en esta sesión — sólo se prueba en un equipo de desarrollo Windows normal.

Un punto concreto a vigilar en la Task 3 del plan (perfiles): la lógica de "no duplicar el job de 720p si el operador hace doble clic" se resuelve mirando `media.Status == "optimizing"` (ya seteado por `EnqueueVariantJob` al encolar), no con una consulta nueva — está explícito en el plan, no inventes un método adicional para esto.

## Al terminar las 4 tasks (o al llegar a un bloqueo real)

Reporte final de cierre de 3B en `.superpowers/sdd/`, mismo formato que `stage-3a-closeout-report.md`: qué quedó implementado, evidencia de la suite completa final, qué prueba manual se hizo (importar, reproducir desde la biblioteca, cambiar de perfil en caliente, generación bajo demanda del 720p, blackout/mute/volumen/ambos modos de transición) y con qué resultado exacto, qué queda fuera de alcance (aceptación física N3060, cualquier cosa de la etapa 4), y la lista de commits locales con sus hashes. Confirmá de nuevo `git status --short` y `git log` mostrando que todo es local, sin `push`, antes de avisarme que terminaste.
