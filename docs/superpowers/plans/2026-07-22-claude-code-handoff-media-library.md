# Prompt de handoff para Claude Code — etapa 3 (biblioteca multimedia y cola FFmpeg)

> Este archivo es el prompt autocontenido a pegar en Claude Code (local, con SDK real). No es parte del diseño ni del plan en sí; es la orden de ejecución. Podés borrarlo o dejarlo como referencia una vez que la etapa 3 esté cerrada.

---

Quiero que implementes la etapa 3 de Renuevo Presenter (biblioteca multimedia y cola FFmpeg) desde el estado actual del repositorio local.

## Primer paso obligatorio — leer antes de tocar nada

1. `C:\Users\pmpel\projects\renuevo-presenter\CLAUDE.md` completo.
2. `docs/superpowers/specs/2026-07-22-media-library-and-ffmpeg-design.md` completo.
3. `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3a.md` completo.
4. `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3b.md` completo (para entender qué queda deliberadamente fuera de 3A, aunque no la vayas a ejecutar todavía).
5. Los archivos de código que ambos planes van a modificar, de punta a punta, antes de escribir nada: `src/Renuevo.Presenter/Library/LibraryDatabase.cs`, `SongLibrary.cs`, `PlaylistLibrary.cs`, `BibleLibrary.cs` (para copiar el mismo patrón SQL sin ORM), `src/Renuevo.Presenter/App.xaml.cs`, `src/Renuevo.Presenter/MainWindow.xaml` y `MainWindow.xaml.cs` completos (en particular el bloque "Cola multimedia (etapa 3)" y el botón "Elegir MP4…"/`OnSelectBackground`, que 3A NO toca).

## Verificar el estado real antes de implementar

Ejecutá y pegá el resultado exacto en el primer reporte:

```powershell
git status --short
git branch -vv
git log -5 --oneline --decorate
```

Estado esperado: rama `main`, HEAD en `2c701d3 docs: plan the media library and FFmpeg queue stage (3A/3B)`, con `8a47d05 docs: design the media library and FFmpeg stage` y `c2a6289 fix: correct MainWindow grid margin` (= `origin/main`) debajo. Working tree limpio. Si algo no coincide, parar y decírmelo — no asumas y no continúes.

No asumas que los checkboxes sin marcar en los planes implican trabajo pendiente distinto del que decidamos juntos: en este caso sí es trabajo pendiente real (la etapa 3 no tiene ningún commit de código todavía), pero para etapas anteriores (1 y 2) confirmá siempre contra código/commits/reportes en `.superpowers/sdd/`, no contra los checkboxes solos.

## Aislamiento de trabajo

Usá un worktree o rama aislada para esta etapa (por ejemplo `git worktree add ../renuevo-presenter-stage3 -b stage3-media-library`), de forma que el repositorio principal en `main` quede intacto mientras trabajás. Commits locales únicamente, sin `push`, igual que en las etapas anteriores.

## Alcance de esta sesión: sólo el plan 3A

Ejecutá **únicamente** `docs/superpowers/plans/2026-07-22-media-library-and-ffmpeg-3a.md`, Tasks 1 a 9, en orden. **No empieces el plan 3B** en esta sesión, aunque tengas tiempo o contexto de sobra: 3B depende de que 3A esté cerrada, verificada (build + suite + manual) y revisada por mí, y ese cierre es una decisión mía explícita, no algo que se infiera de que "el código compila". Si terminás las 9 tasks de 3A con todo verde, avisame y esperá antes de tocar 3B.

## Ejecución de cada task (1 a 9 del plan 3A)

Para cada task, en este orden exacto:

1. Escribir el test que falla por la razón esperada (RED), ejecutar el comando de test focal, y registrar el mensaje de error real (no "no compila" genérico).
2. Implementación mínima para pasar ese test (GREEN).
3. Repetir RED/GREEN para cada paso listado en la task del plan — no saltear pasos ni combinarlos aunque parezcan triviales.
4. Al cerrar la task completa:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\verify-env.ps1
   dotnet restore RenuevoPresenter.slnx --locked-mode
   dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
   dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
   git diff --check
   git status --short
   ```
   Si `restore --locked-mode` falla, capturá la salida diagnóstica completa antes de tocar código o lockfiles — no lo diagnostiques por suposición (ver nota de la sesión anterior: un `restore --locked-mode` aislado había devuelto exit code 1 sin errores concretos en un entorno distinto; si vuelve a pasar acá, investigalo con evidencia real, no lo ignores ni lo arregles a ciegas).
5. Commit local exclusivo de esa task, mensaje en el estilo de los commits existentes (`feat: ...` en imperativo, como los que ya están en el historial).
6. Revisión independiente de la task recién cerrada (podés usar un subagente o revisar vos mismo con otra pasada): confirmar RED/GREEN real, `ProcessStartInfo.ArgumentList` en todo lugar que invoque un proceso externo, ningún test de la suite rápida invoca FFmpeg/FFprobe real, ninguna falla simulada deja archivos huérfanos bajo `tmp\`.
7. Dejar un reporte en `.superpowers/sdd/task-N-report.md` (mismo formato que los reportes existentes de las etapas 1 y 2: cambios, evidencia RED/GREEN exacta con los mensajes de error/éxito reales, verificación de suite completa con el resultado exacto, concerns/pendientes, confirmación de que el commit es local sin `push`). Numerá los reportes continuando la numeración existente (el último es `task-12-report.md`; este empieza en `task-13-report.md`, uno por cada task del plan 3A que cierres, del 1 al 9 del plan mapeados a `task-13` a `task-21`).

## Dónde detenerte y preguntarme

Parar y pedirme una decisión explícita, sin improvisar, si encontrás:

- Una ambigüedad real de diseño no cubierta por la especificación ni por el plan (no una duda menor resoluble releyendo el archivo).
- Algo que sólo se puede verificar con una prueba física (por ejemplo, cualquier afirmación sobre rendimiento real en el equipo mínimo N3060 — no la hagas, ni la simules, ni la inventes).
- Una dependencia externa no aprobada (cualquier paquete NuGet nuevo, cualquier binario, cualquier herramienta no mencionada en el plan). Los binarios de FFmpeg/FFprobe reales NO se descargan ni se commitean en esta sesión — el plan ya lo señala explícitamente (Task 2 y Task 9 usan rutas que en producción apuntarían a `tools/ffmpeg/`, pero ningún test de la suite obligatoria depende de que esos binarios existan).
- Cualquier caso en el que el plan y la especificación parezcan contradecirse.

No declares nada "terminado" ni "listo" sin la verificación fresca de este mismo prompt (build + test + `git diff --check` ejecutados en tu sesión, con resultado exacto pegado en el reporte). No afirmes en ningún reporte que el prototipo o la etapa 3 están listos para uso en vivo: eso sigue condicionado a la aceptación física N3060 (`docs/testing/n3060-prototype-acceptance.md`), que sigue pendiente y no se toca en esta sesión.

## Al terminar las 9 tasks de 3A (o al llegar a un bloqueo real)

Dejá un reporte final de cierre de 3A en `.superpowers/sdd/` (además de los reportes por task) resumiendo: qué quedó implementado, evidencia de la suite completa final, qué prueba manual se hizo y con qué resultado exacto (sin inventar métricas), qué queda explícitamente fuera de alcance (3B, aceptación N3060), y la lista de commits locales creados con sus hashes. Confirmá de nuevo `git status --short` y `git log` mostrando que todo es local, sin `push`, antes de avisarme que terminaste.
