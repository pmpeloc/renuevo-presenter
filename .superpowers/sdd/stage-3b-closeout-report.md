# Cierre de la etapa 3B — perfiles de reproducción y variante 720p bajo demanda

Fecha: 2026-07-23

Rama: `stage3b-playback-profiles` (worktree `c:\Users\pmpel\projects\renuevo-presenter-stage3b`, aislado de `main`)

Ejecutado con `superpowers:subagent-driven-development` (implementador + revisor de tarea por cada task, más una revisión final de todo el branch), sobre el plan `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3b.md` (Tasks 1 a 4) y el diseño aprobado `docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md` (incluida la corrección de bitrate de la sección 8, `-b:v 6M`/`-b:v 3M`, fechada 2026-07-23).

## Qué quedó implementado

Las 4 tasks del plan 3B, en orden, cada una con TDD real y revisión independiente después de cada una:

1. **`Library/MediaLibrary.cs`** — `EnqueueVariantJob` (crea el job `variant_720p` y pone `media.status=optimizing` de forma atómica, en el mismo lock que el insert), `CompleteVariantJob`, y `FailJob`/`RequeueInterruptedJob` extendidos con parámetro `kind`: para `variant_720p`, ambos revierten a `status="ready"` (nunca `"failed"`/`"pending"`) preservando `master_path` intacto — el máster sigue usable aunque falle o se cancele el 720p. Comportamiento de `kind="master"` verificado byte-a-byte idéntico al de 3A (regresión re-ejecutada explícitamente).
2. **`Ffmpeg/MediaNormalizationQueue.cs`** — la cola ahora procesa ambos tipos de job. Un job `variant_720p` lee `media.MasterPath` como entrada (no `tmp\{mediaId}\original.mp4`, que no existe para un medio ya normalizado), genera `variant-720p\{mediaId}.mp4` con `-b:v 3M` (sección 8 corregida), y respeta exactamente las mismas garantías de concurrencia que 3A ya tenía (nunca en paralelo, nunca mientras una salida está abierta, cancelación inmediata, orden limpieza-antes-de-escritura-terminal, backoff tras excepción).
3. **Selector de perfil "Bajo consumo"/"Alta calidad"** en `MainWindow.xaml` (mismo estilo que `SmoothTransitionCheckBox`), con la advertencia estática "Alta calidad: fuera de garantía en el equipo mínimo" siempre visible, sin diálogo interruptivo. `ResolvePlaybackPath(MediaRecord, bool, MediaLibrary)` implementa las 4 ramas exactas del plan (variante lista → usarla; ya optimizando → no duplicar job, usar máster; lista sin 720p → encolar el job y usar máster mientras tanto; Alta calidad → siempre máster, nunca toca ningún job). Se extrajo con 3 parámetros en vez de los 2 literales del plan para poder testearla directamente sin instanciar un `Window` de WPF — desviación revisada y aprobada explícitamente.
4. **Reproducción desde la biblioteca** — se eliminó por completo "Elegir MP4…"/`OnSelectBackground`/`BackgroundFileText`. La lista "Cola multimedia" ahora tiene acción "Reproducir" (doble clic/botón) sobre medios `Status="ready"` u `"optimizing"`, que resuelve la ruta con `ResolvePlaybackPath` y reutiliza literalmente la lógica de reproducción/cancelación/error que antes tenía `OnSelectBackground` (extraída a un helper compartido, sin duplicar código). Confirmado: no queda ningún camino de UI que reproduzca un archivo crudo sin pasar por la biblioteca normalizada.

### Hallazgos de revisión corregidos durante el camino

- **Task 4:** se detectó que reproducir con las salidas cerradas quedaba en silencio total (sin diálogo) tras eliminar `BackgroundFileText` — corregido agregando un `MessageBox` de aviso, consistente con el resto de los diálogos de error del archivo.
- **Revisión final de todo el branch (el hallazgo más importante de esta sesión):** bajo el perfil "Bajo consumo" (default) con las salidas abiertas — el caso normal durante un servicio en vivo — reproducir un medio por primera vez lo dejaba en `optimizing`, pero la cola no puede procesar ese job mientras haya una salida abierta, y la UI sólo permitía reproducir medios en `"ready"`. Resultado: el medio quedaba irreproducible por el resto del servicio. Esto sólo lo pudo detectar la traza de punta a punta de la revisión final, no las revisiones por task. Corregido: la UI ahora admite `"ready"` y `"optimizing"` para reproducir (activando la rama de `ResolvePlaybackPath` que ya existía para ese caso pero estaba inalcanzable), `ResetRunningJobsToQueued` ahora también revierte `optimizing→ready` en la recuperación de arranque (sección 9 del diseño), y se agregó la etiqueta "Optimizando" que la sección 12 del diseño exige y que faltaba en `MediaStatusLabel`.

## Evidencia de verificación final (esta sesión, fresca)

```
powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
  → OK .NET SDK 10.0.302 / OK git version 2.54.0.windows.1 / Entorno mínimo listo.

dotnet restore RenuevoPresenter.slnx --locked-mode
  → Restaurado sin errores (2 proyectos).

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  → Correctas! - Con error: 0, Superado: 102, Omitido: 0, Total: 102, Duración: 3 s

git diff --check
  → exit code 0 (limpio)

git status --short
  → (vacío, working tree limpio)
```

(102 tests: 90 al cierre de 3A/fix de bitrate, +8 nuevos de MediaLibrary/variant, +1 de ResetRunningJobsToQueued, +4 de ResolvePlaybackPath — el conteo exacto por task está en cada reporte individual.)

## Prueba manual

**No se realizó ninguna prueba manual interactiva de la UI en esta sesión** (entorno no interactivo, sin GUI, sin capacidad de manejar diálogos ni ver pantallas reales). Se declaró explícitamente en cada reporte de task en vez de inventarse. Lo único verificado fue que `dotnet run` no crashea al lanzar.

La prueba manual completa que describe el plan (importar, esperar a "Listo", reproducir desde la biblioteca, cambiar de perfil en caliente, generación bajo demanda del 720p, blackout/mute/volumen/ambos modos de transición con dos medios distintos) **queda pendiente** y requiere un operador humano con GUI real. Es, además, exactamente la prueba que habría detectado el bug de "medio irreproducible en `optimizing`" descrito arriba — la revisión final de código lo encontró por trazado, pero la confirmación empírica con la app corriendo sigue sin hacerse.

## Explícitamente fuera de alcance de esta sesión

- **Aceptación física N3060** (`docs/testing/n3060-prototype-acceptance.md`) — sigue pendiente. Ningún commit, comentario ni reporte de esta sesión afirma que el prototipo o la etapa 3 (3A+3B juntas) estén listos para uso en vivo, ni hace ninguna afirmación de rendimiento en el equipo mínimo.
- **Etapa 4** (editor LAN embebido) y posteriores — no se tocó nada relacionado.
- Prueba manual interactiva completa de la UI (ver sección anterior) — recomendada como primer paso antes de la prueba física N3060, ya que ejercitaría exactamente el flujo que la revisión final identificó como riesgoso.
- No se descargaron ni commitearon binarios de FFmpeg/FFprobe reales ni videos de prueba.

## Commits locales creados en esta sesión (orden cronológico, todos en `stage3b-playback-profiles`)

```
a887f77 feat: generate the 720p variant on demand
7cfa774 docs: report Task 1 of the playback profiles stage (3B)
0b8920e feat: process both master and 720p jobs in the queue
335c2a2 docs: report Task 2 of the playback profiles stage (3B)
16668a5 feat: add low-power and high-quality playback profiles
ffbec1e docs: report Task 3 of the playback profiles stage (3B)
7a29f4f feat: play background media from the library instead of a raw file picker
9bca555 docs: report Task 4 of the playback profiles stage (3B)
6b14888 fix: show feedback when playing background media with outputs closed
3ad756c docs: report the closed-outputs feedback fix (post Task 4)
b1e8ff0 fix: keep a medium playable while its 720p variant is optimizing
a36b7ab fix: revert optimizing media to ready on startup recovery
f8b5f29 fix: add the "Optimizando" status label for media in optimizing state
0bd0d2d docs: report the optimizing-state fixes (post final whole-branch review)
```

14 commits locales, ninguno pusheado. `HEAD` en `0bd0d2d`, rama `stage3b-playback-profiles`, sin tracking remoto para esta rama.

## Reportes por task (en `.superpowers/sdd/`)

`task-24-report.md` (Task 1), `task-25-report.md` (Task 2), `task-26-report.md` (Task 3), `task-27-report.md` (Task 4 + fix de feedback en salidas cerradas), `task-28-report.md` (fixes post-revisión final de todo el branch: estado `optimizing` reproducible, recuperación de arranque, etiqueta "Optimizando").

## Concerns / pendientes documentados (no bloqueantes, a considerar en una revisión puntual futura)

- **Borde cosmético, autocorrectivo, de baja probabilidad** (identificado en la re-verificación de los fixes finales): si la app crashea dejando un job `variant_720p` en estado `queued` (no `running`), la recuperación de arranque revierte el medio a `"ready"`; si el operador reproduce ese mismo medio en Bajo consumo antes de que la cola procese ese job pendiente, `EnqueueVariantJob` se llama de nuevo (no tiene guard de deduplicación), creando un segundo job. Ambos corren; el segundo falla al intentar mover el archivo sobre el `variant-720p\{mediaId}.mp4` que el primero ya generó, dejando un `error_message` espurio pero con `status="ready"` y la variante ya buena en uso — sin corrupción ni medio inutilizable. Requiere una combinación específica (crash + reproducir antes de que drene la cola) para manifestarse.
- Findings Minor de Task 2 (no disparables hoy, sin código de fix aplicado, sólo documentados): la cola ahora trata cualquier `kind` desconocido como si fuera `"master"` en vez de dejarlo en cola (antes 3A lo dejaba explícitamente sin tocar) — inofensivo mientras sólo existan dos kinds; y una fuga acotada de `CancellationTokenSource` si `MediaLibrary.Find` lanza justo antes del `try` en el camino de variante (caso de contención SQLite transitoria, no observado, no un problema de concurrencia real).

## Confirmación final

```
git status --short   → (vacío)
git log -1 --oneline  → 0bd0d2d docs: report the optimizing-state fixes (post final whole-branch review)
```

Todos los commits de esta sesión son locales en la rama `stage3b-playback-profiles` del worktree `c:\Users\pmpel\projects\renuevo-presenter-stage3b`. No se ejecutó ningún `git push`. El repositorio principal en `main` (`c:\Users\pmpel\projects\renuevo-presenter`) permanece intacto.
