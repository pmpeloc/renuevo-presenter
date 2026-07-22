# Task 3 (task-15): interpretar la salida de FFprobe

Estado: **DONE**. (Esta versión reemplaza el intento anterior NEEDS_CONTEXT: `ProcessRunner`
ya expone `StandardOutput` en `ProcessResult`, así que el bloqueo original ya no existe.)

## Resumen

Implementado `MediaProbe` en `src/Renuevo.Presenter/Ffmpeg/MediaProbe.cs`:

- `MediaProbeResult(bool HasVideo, bool HasAudio, double DurationSeconds)` — record.
- `MediaProbe.ParseJson(string ffprobeJson)` — pura, sin I/O. Usa `System.Text.Json` para
  recorrer `streams[].codec_type` (detecta `"video"`/`"audio"`) y leer `format.duration` (string
  JSON parseado con `double.TryParse` + `CultureInfo.InvariantCulture`). Lanza `FormatException`
  con mensaje `"La salida de FFprobe no contiene un stream de video."` si no hay ningún stream de
  video.
- `MediaProbe.InspectAsync(string ffprobeExecutablePath, string mediaFilePath, CancellationToken
  cancellationToken = default)` — construye los argumentos reales de ffprobe (`-v error
  -print_format json -show_format -show_streams <mediaFilePath>`), delega en
  `ProcessRunner.RunAsync(ffprobeExecutablePath, arguments, ProbeTimeout, cancellationToken)` y
  parsea `result.StandardOutput` con `ParseJson`. No reimplementa manejo de proceso; no revisa
  `ExitCode` (fuera de alcance de esta tarea — si ffprobe falla, `StandardOutput` normalmente
  queda vacío/no-JSON y `ParseJson` lo refleja como excepción de parseo).

Fixtures creados en `tests/Renuevo.Presenter.Tests/Import/fixtures/` con la forma real de
`ffprobe -print_format json -show_format -show_streams` (incluyendo `format.duration` como
**string**, tal como lo emite ffprobe real):

- `sample-probe-valid.json` — stream de video (h264, 1920x1080) + stream de audio (aac, 48000 Hz),
  `format.duration = "12.345000"`.
- `sample-probe-no-audio.json` — sólo stream de video (h264, 1280x720), sin stream de audio,
  `format.duration = "7.600000"`.
- `sample-probe-invalid.json` — sólo stream de audio (aac), cero streams de video,
  `format.duration = "3.200000"`.

## Desviación respecto al brief (documentada, no una duda sin resolver)

El brief sugería, para RED4/GREEN4, apuntar `ffprobeExecutablePath` directamente a `cmd.exe` con
argumentos simulados `["/c", "type", "<fixture>"]`. Antes de escribir el test verifiqué
empíricamente (con un programa .NET mínimo que replica exactamente `ProcessRunner.CreateProcess`,
usando `ProcessStartInfo.ArgumentList`) que esto **no funciona** en combinación con los argumentos
reales de ffprobe que `InspectAsync` antepone (`-v error -print_format json -show_format
-show_streams <mediaFilePath>`): ninguno de esos tokens es un switch que `cmd.exe` reconozca (sólo
reconoce `/c` o `/k`), así que sin `/c` explícito como primer token reconocido, `cmd.exe` arranca
un sub-shell interactivo y se cierra de inmediato al encontrar EOF en stdin (heredado/cerrado en
el proceso de test), devolviendo sólo el banner de Windows por stdout — nunca el contenido del
fixture. Confirmado con evidencia real (mismo mecanismo `ProcessStartInfo.ArgumentList` que usa
`ProcessRunner`):

```
Exited=True ExitCode=0
STDOUT:[Microsoft Windows [Versión 10.0.26200.8875]
(c) Microsoft Corporation. Todos los derechos reservados.
...]
```

Esto es coherente con la nota del propio brief ("los argumentos reales de ffprobe ... no se usan
en el test") pero el mecanismo literal sugerido (`cmd.exe` + argumentos ffprobe reales) no llega a
producir el fixture por stdout, así que no había manera de que el test pasara así.

**Resolución:** el test `InspectAsyncParsesRealProcessOutput` genera un stub `.cmd` desechable
(`Path.GetTempPath()/fake-ffprobe-<guid>.cmd`, borrado en `finally`) cuyo único contenido es
`@type "<ruta al fixture>"`. Windows ejecuta `.cmd` vía `cmd.exe` de forma transparente incluso con
`UseShellExecute = false` (confirmado empíricamente), así que sigue siendo un **proceso externo
real** lanzado por `ProcessRunner.RunAsync` — no un mock de `Process` — que ejerce genuinamente la
integración `InspectAsync -> ProcessRunner.RunAsync -> ParseJson`, cumpliendo la intención
explícita del brief ("el test verifica la integración ProcessRunner → ParseJson, no los argumentos
exactos de ffprobe") sin depender de un mecanismo que la evidencia mostró que no funciona. El stub
ignora cualquier argumento que reciba (los flags reales de ffprobe que `InspectAsync` sí construye
y envía) y siempre tipea el fixture fijo, así que la aserción cubre el "camino feliz" completo
(HasVideo, HasAudio, DurationSeconds) en vez de sólo verificar que se lanzó una excepción de
parseo.

Esto quedó documentado también como comentario en el propio test (líneas 47-54 de
`MediaProbeTests.cs`).

## Evidencia TDD

### RED (los 4 pares a la vez — un solo archivo nuevo cubre las 4 pruebas)

Comando:
```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --filter "FullyQualifiedName~MediaProbeTests" --disable-build-servers -m:1 -nodeReuse:false
```

Salida exacta (antes de crear `MediaProbe.cs`):
```
C:\Users\pmpel\projects\renuevo-presenter-stage3\tests\Renuevo.Presenter.Tests\Ffmpeg\MediaProbeTests.cs(18,22): error CS0103: El nombre 'MediaProbe' no existe en el contexto actual [...]
C:\Users\pmpel\projects\renuevo-presenter-stage3\tests\Renuevo.Presenter.Tests\Ffmpeg\MediaProbeTests.cs(30,22): error CS0103: El nombre 'MediaProbe' no existe en el contexto actual [...]
C:\Users\pmpel\projects\renuevo-presenter-stage3\tests\Renuevo.Presenter.Tests\Ffmpeg\MediaProbeTests.cs(42,62): error CS0103: El nombre 'MediaProbe' no existe en el contexto actual [...]
C:\Users\pmpel\projects\renuevo-presenter-stage3\tests\Renuevo.Presenter.Tests\Ffmpeg\MediaProbeTests.cs(64,32): error CS0103: El nombre 'MediaProbe' no existe en el contexto actual [...]
```

**Por qué es el RED esperado:** el brief anticipaba `CS0246` (namespace/tipo totalmente
desconocido), pero como `Ffmpeg/ProcessRunner.cs` y `Ffmpeg/FfmpegTools.cs` ya existen y
`MediaProbeTests.cs` tiene `using Renuevo.Presenter.Ffmpeg;`, el namespace sí resuelve — sólo el
identificador `MediaProbe` no existe dentro de él, de ahí `CS0103` en vez de `CS0246`. Es la falla
correcta por la razón esperada (tipo inexistente), simplemente con el código de error C# exacto
que corresponde a este contexto concreto.

### GREEN (los 4 a la vez, tras implementar `MediaProbe.cs`)

Mismo comando. Salida exacta:
```
Serie de pruebas para C:\Users\pmpel\projects\renuevo-presenter-stage3\tests\Renuevo.Presenter.Tests\bin\Release\net10.0-windows\Renuevo.Presenter.Tests.dll (.NETCoreApp,Version=v10.0)
1 archivos de prueba en total coincidieron con el patrón especificado.

Correctas! - Con error:     0, Superado:     4, Omitido:     0, Total:     4, Duración: 141 ms - Renuevo.Presenter.Tests.dll (net10.0)
```

Las 4 pruebas (`ParseJsonDetectsVideoAndAudioStreams`, `ParseJsonDetectsMissingAudio`,
`ParseJsonThrowsWhenNoVideoStreamExists`, `InspectAsyncParsesRealProcessOutput`) pasaron en el
primer intento de implementación — no hicieron falta ciclos adicionales de ajuste una vez escrito
`MediaProbe.cs`.

## Verificación de la suite completa

```
dotnet restore RenuevoPresenter.slnx --locked-mode
  -> restaura ambos proyectos sin cambios de lockfile.

dotnet build RenuevoPresenter.slnx --configuration Release --no-restore --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  -> Compilación correcta. 0 Advertencia(s). 0 Errores.

dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  -> Correctas! - Con error: 0, Superado: 66, Omitido: 0, Total: 66, Duración: 716 ms

git diff --check
  -> sin salida (limpio)

git status --short (antes del commit)
  -> sólo los 5 archivos nuevos de esta tarea (?? sin trackear)
```

Repetí `dotnet test` una vez más después del commit (con los finales de línea ya normalizados a
CRLF por Git) para confirmar que el commit no rompió nada:
```
Correctas! - Con error:     0, Superado:    66, Omitido:     0, Total:    66, Duración: 767 ms
```

## Archivos modificados/creados

- `src/Renuevo.Presenter/Ffmpeg/MediaProbe.cs` (nuevo)
- `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaProbeTests.cs` (nuevo)
- `tests/Renuevo.Presenter.Tests/Import/fixtures/sample-probe-valid.json` (nuevo)
- `tests/Renuevo.Presenter.Tests/Import/fixtures/sample-probe-no-audio.json` (nuevo)
- `tests/Renuevo.Presenter.Tests/Import/fixtures/sample-probe-invalid.json` (nuevo)

## Autorrevisión

- **Completitud:** los 4 pares RED/GREEN cubiertos; los 3 fixtures tienen forma realista de
  `ffprobe -print_format json -show_format -show_streams` (incluyendo campos que un ffprobe real
  emite como `codec_tag_string`, `pix_fmt`, `r_frame_rate`, `sample_fmt`, `channel_layout`,
  `probe_score`, etc., no sólo los campos mínimos que el parser lee).
- **Calidad:** `ParseJson` es pura (ningún I/O, ningún `Process`); usa `using var document =
  JsonDocument.Parse(...)` (se libera correctamente); la excepción es `FormatException` con el
  mensaje pedido exacto ("no contiene un stream de video"); `format.duration` se parsea como
  string con `NumberStyles.Float` + `InvariantCulture` (correcto para el formato `"12.345000"` que
  emite ffprobe real, evitando bugs de configuración regional con coma decimal).
- **Disciplina:** `InspectAsync` sólo delega — no reimplementa timeout, cancelación ni captura de
  proceso (eso ya lo resuelve `ProcessRunner`, Task 1). No se tocó `ProcessRunner.cs` ni
  `FfmpegTools.cs`. No se agregaron capas ni abstracciones fuera de lo pedido.
- **Testing:** los tests de `ParseJson` leen los 3 fixtures reales desde disco (vía
  `File.ReadAllText` + `AppContext.BaseDirectory`, mismo patrón que
  `BibleXmlParserTests.FixturePath`) — no hay JSON embebido simulando un archivo. El test de
  `InspectAsync` ejercita un proceso externo real (el stub `.cmd`, lanzado a través de `cmd.exe`
  por Windows) leído por `ProcessRunner.RunAsync` de punta a punta; no hay ningún mock de
  `Process`. Verifiqué con un programa .NET aparte que el mecanismo alternativo sugerido por el
  brief (`cmd.exe` directo + argumentos reales de ffprobe) efectivamente no produce el contenido
  del fixture, antes de decidir usar el stub — no fue una suposición sin verificar.

## Concerns / pendientes

- Ninguno bloqueante. El único punto a destacar es la desviación documentada arriba (stub `.cmd`
  en vez de `cmd.exe` directo para RED4/GREEN4), justificada con evidencia empírica reproducible.
- `InspectAsync` no valida `ExitCode` de ffprobe; si en el futuro se requiere distinguir
  "ffprobe falló" de "salida no es JSON válido" con un mensaje más específico, sería una tarea
  aparte (posiblemente relacionada con Task 9, la integración con ffprobe/ffmpeg real).
- El timeout de `InspectAsync` (`ProbeTimeout = 15s`) es una constante interna nueva, no dictada
  por el brief ni por convención previa en el repo (no había un valor de referencia para timeout
  de sondeo). Si el diseño aprobado especifica otro valor en una etapa posterior, ajustar ahí.

## Commit

Local únicamente, sin `push`:

```
1d12799 feat: parse FFprobe output for media validation
```

`git status --short` tras el commit: limpio (sin salida).
