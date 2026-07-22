# Task 13b report: `ProcessRunner.StandardOutput` — captura acotada de stdout

(Extensión de Task 13 / Task 1 del plan, para resolver el gap con Task 3 `MediaProbe`, decidido por el owner del proyecto: agregar `StandardOutput` a `ProcessResult`, acotado a 4 MB de forma defensiva.)

## Status

Implementado. `ProcessResult` ahora tiene `StandardOutput` (stdout completo capturado, acotado a 4 MB) además de `ExitCode` y `StandardErrorTail`. El drenado de stdout dejó de descartarse a `Stream.Null` y ahora se acumula en un `StringBuilder` hasta el límite, siguiendo drenando (y descartando) el resto del stream sin bloquear, con el mismo patrón de tarea async ya usado para stderr, y sigue siendo esperado por `AwaitDrainTasksIgnoringExceptionsAsync` en el `finally` (no se reintrodujo la carrera fire-and-forget que ya se había corregido antes en este archivo).

## Archivos

- `src/Renuevo.Presenter/Ffmpeg/ProcessRunner.cs` (modificado)
- `tests/Renuevo.Presenter.Tests/Ffmpeg/ProcessRunnerTests.cs` (modificado)

## Diseño de la captura acotada

- `StandardOutputMaxBytes = 4 * 1024 * 1024` (constante privada, valor de producción fijo).
- Nuevo método `DrainStandardOutputAsync(StreamReader reader, int maxLength)`: lee en bloques de 8192 chars con `ReadAsync`, agrega al `StringBuilder` sólo mientras `builder.Length < maxLength` (recortando el último bloque si excede el límite), pero sigue leyendo el resto del stream en el `while` para no dejar la pipe llena — nunca deja de drenar, sólo deja de acumular.
- El límite se mide en **caracteres** decodificados (no bytes crudos exactos): es una aproximación razonable dado que la salida de `ffprobe -print_format json` es texto/JSON, y el propósito del límite es defensivo (proceso hijo patológico), no una garantía exacta de bytes.
- En el camino de éxito de `RunAsync`, se usa `stdoutDrainTask.IsCompletedSuccessfully ? stdoutDrainTask.Result : string.Empty` — espeja el mismo espíritu "best-effort" que ya aplicaba `AwaitDrainTasksIgnoringExceptionsAsync` para stderr: un fallo en el drenado de stdout (p. ej. `ObjectDisposedException` por una carrera de lectura) no debe convertirse en una excepción inesperada en el camino feliz, sólo en stdout vacío.

## Decisión de testeo del límite (sin tocar el .csproj, sin generar 4 MB reales)

El brief permitía explícitamente hacer el límite testeable con un umbral chico si 4 MB no era práctico de generar en un test. Elegí: marcar `DrainStandardOutputAsync` como `internal` (en vez de `private`) y agregar `[assembly: InternalsVisibleTo("Renuevo.Presenter.Tests")]` directamente en `ProcessRunner.cs` (los atributos de ensamblado pueden vivir en cualquier archivo .cs, no requieren `AssemblyInfo.cs` separado). Esto mantiene el cambio confinado a los dos archivos indicados en el alcance (no toqué ningún `.csproj`), evita reflection en el test, y permite un test rápido y no frágil que llama directamente a la lógica de recorte con un umbral de 10 caracteres sobre un `StreamReader` de 1000 caracteres en memoria — sin spawnear ningún proceso. La constante de producción queda en 4 MB, sin cambios.

## TDD

### RED — build fallido antes de implementar

Comando: `dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false`

Errores reales (con los 2 tests nuevos ya escritos, antes de tocar `ProcessRunner.cs`):
```
ProcessRunnerTests.cs(35,41): error CS1061: "ProcessResult" no contiene una definición para "StandardOutput" ...
ProcessRunnerTests.cs(45,44): error CS0117: 'ProcessRunner' no contiene una definición para 'DrainStandardOutputAsync'
```
Confirma que ambos tests nuevos fallan por la razón esperada (miembros inexistentes), no por un typo accidental.

### GREEN — build + tests tras implementar

Comando: `dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false`
```
Compilación correcta.
    0 Advertencia(s)
    0 Errores
```

Comando: `dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~ProcessRunnerTests`
```
Correctas! - Con error:     0, Superado:     5, Omitido:     0, Total:     5, Duración: 735 ms
```

Los 5 tests de `ProcessRunnerTests`:
1. `CapturesExitCodeAndStandardErrorTail` (preexistente, sin cambios) — sigue en verde.
2. `CancelsProcessWhenTokenIsCancelled` (preexistente, sin cambios) — sigue en verde.
3. `ThrowsWhenTimeoutElapsesEvenWithoutExternalCancellation` (preexistente, sin cambios) — sigue en verde.
4. `CapturesStandardOutput` (nuevo) — `cmd.exe /c "echo hello"`, asserts `result.StandardOutput` contiene `"hello"`.
5. `DrainStandardOutputStopsAccumulatingPastTheLimit` (nuevo) — llama `ProcessRunner.DrainStandardOutputAsync` directamente con un `StreamReader` de 1000 `'a'` y `maxLength = 10`; asserts que el resultado tiene exactamente 10 caracteres y son `"aaaaaaaaaa"` — confirma que la acumulación se detiene en el límite sin importar cuánto más haya en el stream.

Los 3 tests preexistentes no fueron modificados (confirmado por diff: sólo se agregaron los 2 nuevos `[Fact]` y los `using` que necesitan).

### Suite completa

Comando: `dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false`
```
Correctas! - Con error:     0, Superado:    62, Omitido:     0, Total:    62, Duración: 765 ms
```

## Verificación final

- `git diff --check`: sin errores de whitespace reales (sólo advertencias normales de normalización LF→CRLF por `core.autocrlf=true`, exit code 0).
- `git status --short` tras el commit: limpio salvo archivos ignorados/no relacionados con esta tarea (no se tocó nada fuera de los 2 archivos indicados).
- Commit local creado (sin `push`): `6205de6 feat: capture bounded standard output in ProcessRunner`, con sólo `src/Renuevo.Presenter/Ffmpeg/ProcessRunner.cs` y `tests/Renuevo.Presenter.Tests/Ffmpeg/ProcessRunnerTests.cs` en el diff (`2 files changed, 64 insertions(+), 5 deletions(-)`).

## Concerns / pendientes

- El límite de 4 MB se mide en caracteres decodididos por `StreamReader`, no en bytes crudos de la pipe. Para la salida de `ffprobe -print_format json` (ASCII/UTF-8 de un solo byte por carácter en la práctica) esto es equivalente; si en el futuro se usa `ProcessRunner` para stdout con muchos caracteres multi-byte, el límite real en bytes de texto fuente podría ser algo mayor a 4 MB en casos raros. No até esto a ninguna necesidad actual del plan, sólo lo dejo anotado.
- Se agregó `InternalsVisibleTo` hacia `Renuevo.Presenter.Tests` — es la primera vez que se usa este mecanismo en el repo (no había precedente). Es un cambio mínimo y confinado a `ProcessRunner.cs`, pero si el equipo prefiere otro patrón de testeo para límites internos en el futuro, vale la pena homogeneizar.
- Task 3 (`MediaProbe`) queda desbloqueada para delegar en `ProcessRunner.RunAsync` y leer `result.StandardOutput` sin cambios de firma en `RunAsync` — no se tocó su interfaz pública salvo el nuevo campo en el record `ProcessResult`.

## Fix: cap unit mismatch (post-review)

Un reviewer marcó (Important) que `StandardOutputMaxBytes` se pasaba como `maxLength` a `DrainStandardOutputAsync`, que acota `StreamReader.ReadAsync(char[], ...)` — es decir, caracteres UTF-16 decodificados, no bytes crudos. Como `char` ocupa 2 bytes en la representación interna de `string`/`StringBuilder` de .NET, tanto el nombre de la constante como su comentario ("guards against a pathological/misbehaving child process filling memory") afirmaban un límite de memoria de 4 MB que en realidad no se garantiza: para el caso común ASCII/UTF-8 la memoria administrada retenida puede llegar a ~2x eso (~8 MB).

### Cambio

- Renombrada la constante `StandardOutputMaxBytes` → `StandardOutputMaxChars` (mismo valor numérico, `4 * 1024 * 1024`, sigue siendo un límite generoso y defensivo para el JSON de `ffprobe`, normalmente de pocos KB).
- Comentario corregido para indicar honestamente que el límite cuenta caracteres UTF-16 retenidos en el `StringBuilder`/`string`, con ~2 bytes por carácter en la representación de .NET, y que el peor caso de memoria retenida es de ~8 MB, no 4 MB.
- El parámetro `maxLength` de `DrainStandardOutputAsync` ya era neutral respecto a la unidad (no decía "bytes" en ningún lado), así que no requirió cambios.
- Sin cambios de comportamiento: pure rename + doc fix.

### Verificación

- `dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false` → `Compilación correcta. 0 Advertencia(s) 0 Errores`.
- `dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~ProcessRunnerTests` → `Correctas! - Con error: 0, Superado: 5, Omitido: 0, Total: 5, Duración: 798 ms`.
- Suite completa: `dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false` → `Correctas! - Con error: 0, Superado: 62, Omitido: 0, Total: 62, Duración: 772 ms`.
- `git diff --check`: sin errores (sólo advertencia normal de normalización LF→CRLF).
- `git status --short` tras el commit: limpio.
- Commit local (sin `push`): `a452c39 fix: name and document the stdout cap as characters, not bytes`, sólo `src/Renuevo.Presenter/Ffmpeg/ProcessRunner.cs` en el diff (`1 file changed, 5 insertions(+), 2 deletions(-)`).
