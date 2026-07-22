# Task 5 (media library / FFmpeg stage): import a media file without touching the original

Branch: `stage3-media-library` (worktree `C:/Users/pmpel/projects/renuevo-presenter-stage3`), no push.

## What was implemented

- `src/Renuevo.Presenter/Ffmpeg/MediaImporter.cs` — new `static class MediaImporter` with the
  exact interface from the brief:
  ```csharp
  public static async Task<MediaRecord> ImportAsync(
      MediaLibrary library, string sourcePath, string mediaRootDirectory,
      string ffprobeExecutablePath, CancellationToken cancellationToken = default)
  ```
  Sequence:
  1. `new FileInfo(sourcePath).Length` checked against `MaxSourceSizeBytes` (2 GB, `internal
     const`) **before** any copy or directory creation — an oversized file is rejected without
     touching disk a second time.
  2. Copy is staged under a scratch id: `{mediaRootDirectory}\tmp\{scratchGuid}\original.mp4`,
     via `File.Copy(sourcePath, copyPath, overwrite: false)` (read-only open of `sourcePath`,
     never reopened afterward).
  3. `MediaProbe.InspectAsync(ffprobeExecutablePath, copyPath, cancellationToken)` runs on the
     copy.
  4. On success: `library.Create(sourcePath)` + `library.EnqueueJob(record.Id, "master")`, then
     `Directory.Move` renames the scratch directory to the *real* media id
     (`tmp\{record.Id}\original.mp4`) — see "Open question" below.
  5. On any exception (oversized skip aside, which never creates a directory): the scratch/temp
     directory is deleted recursively in a `catch { TryDeleteDirectory(...); throw; }`, then the
     original exception is rethrown unchanged. No row is ever written to `media` on a failure
     path (the DB insert happens after the probe succeeds).
- `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaImporterTests.cs` — 4 tests, real SQLite
  `LibraryDatabase`/`MediaLibrary`, real filesystem in a temp `mediaRoot`, real `MediaProbe` run
  through a throwaway `.cmd` ffprobe stub (same pattern as `MediaProbeTests`), no mocks.

## Open question resolution (temp directory disposal — affects Task 6)

The brief's own wording left this ambiguous: "...dispone del directorio temporal (queda para que
`MediaNormalizationQueue`, Task 6, lo retome — o se documenta explícitamente si esta task deja el
temporal listo para que la cola lo use directamente, evitando copiar dos veces)."

**Decision made:** on success, the temp directory is **not** deleted. It is renamed from its
scratch id to the real `record.Id` and left in place at
`{mediaRootDirectory}\tmp\{record.Id}\original.mp4`. Rationale:
- `MediaNormalizationQueue` (Task 6) will pull jobs via `library.NextQueuedJob()`, which returns
  `MediaId`. For the queue to locate the already-copied, already-probed file without re-copying
  the operator's original a second time, the temp file must be discoverable *by media id*.
- `MediaLibrary.Create` assigns the media id internally (no way to pass one in), so the copy
  cannot be staged directly under the final id from the start — hence the scratch-id-then-rename
  two-step.
- Deleting the temp directory immediately after a successful import, only for Task 6 to have to
  re-copy the source from scratch, would directly contradict "evitando copiar dos veces" in the
  brief.
- Cleanup (`TryDeleteDirectory`) is used **only** on the failure path, matching RED 2's explicit
  requirement that `tmp\` end up empty after a rejected import.

This is tested explicitly in `ImportAsyncCreatesPendingMediaAndQueuedJobOnSuccess`, which asserts
`File.Exists({mediaRoot}\tmp\{record.Id}\original.mp4)` after a successful import — making the
contract concrete for whoever implements Task 6, not just documented in prose.

**Flag for Task 6:** the queue must treat `tmp\{mediaId}\original.mp4` as the already-validated
master-job input and must be the one responsible for deleting that directory once it has produced
`master_path`/variant outputs (or on a job failure it should decide independently whether to
requeue in place or clean up — out of scope for Task 5).

## TDD evidence

**RED 1–4 (combined, compile-time):** `MediaImporter` didn't exist yet when all 4 tests were
written together against the brief's fixed interface, so the RED for every test was the same
build failure:
```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
...
error CS0103: El nombre 'MediaImporter' no existe en el contexto actual
    (5 occurrences, one per Assert.* callsite referencing MediaImporter)
ERROR al compilar.
```

**GREEN (all 4 in one implementation pass):** `MediaImporter.cs` written per the design above;
build succeeded immediately, then:
```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter "FullyQualifiedName~MediaImporterTests"

Serie de pruebas para ...Renuevo.Presenter.Tests.dll (.NETCoreApp,Version=v10.0)
1 archivos de prueba en total coincidieron con el patrón especificado.
Correctas! - Con error:     0, Superado:     4, Omitido:     0, Total:     4, Duración: 450 ms
```

Per-test mapping to the brief's RED/GREEN pairs:
- **RED/GREEN 1** — `ImportAsyncRejectsFilesOverSizeLimit`: creates a sparse file via
  `FileStream.SetLength(MaxSourceSizeBytes + 1)` (no real 2 GB written), asserts
  `InvalidDataException`, `library.List()` empty, and `tmp\` has no orphaned entries.
- **RED/GREEN 2** — `ImportAsyncRejectsInvalidMediaAndCleansUpTemp`: plain-text `sourcePath`
  named `.mp4`, ffprobe stub types `sample-probe-invalid.json` (no video stream) →
  `FormatException` from `MediaProbe.ParseJson`, `library.List()` empty, `tmp\` empty afterward.
- **RED/GREEN 3** — `ImportAsyncCreatesPendingMediaAndQueuedJobOnSuccess`: ffprobe stub types
  `sample-probe-valid.json` → `record.Status == "pending"`, `library.NextQueuedJob()` returns a
  `queued` job with `Kind == "master"` and `MediaId == record.Id`; also asserts the temp-file
  contract from the open-question resolution above.
- **RED/GREEN 4** — `ImportAsyncNeverReopensOrModifiesTheOriginalFile`: SHA-256 hash + byte
  comparison of `sourcePath` before/after `ImportAsync`, exercised on **both** the success path
  and the failure (invalid-media) path, per the brief's "éxito o falla" wording. No code change
  was needed for GREEN here — it passed by construction (only `File.Copy` ever touches
  `sourcePath`, and only in read mode).

## Full-suite verification (this session, fresh)

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  Renuevo.Presenter -> ...\bin\Release\net10.0-windows\Renuevo.Presenter.dll
  Renuevo.Presenter.Tests -> ...\bin\Release\net10.0-windows\Renuevo.Presenter.Tests.dll
  Compilación correcta. 0 Advertencia(s) 0 Errores

dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
  Correctas! - Con error: 0, Superado: 79, Omitido: 0, Total: 79, Duración: 906 ms
```

`git diff --check`: exit 0, no output (no whitespace/CRLF issues).

`git status --short` (pre-commit): only the two new files —
```
?? src/Renuevo.Presenter/Ffmpeg/MediaImporter.cs
?? tests/Renuevo.Presenter.Tests/Ffmpeg/MediaImporterTests.cs
```

## Files changed

- `src/Renuevo.Presenter/Ffmpeg/MediaImporter.cs` (new)
- `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaImporterTests.cs` (new)

No existing files were modified. No new NuGet dependencies. No changes to
`Directory.Packages.props`.

## Self-review

- **Completeness:** all 4 RED/GREEN pairs implemented and passing, plus the final full-suite +
  `git diff --check` step.
- **Quality:** size check happens strictly before any directory creation or copy
  (`FileInfo.Length` is the very first thing read). Cleanup on failure removes the entire scratch
  directory recursively, verified empty by two separate tests (oversized-file path creates no
  `tmp\` entry at all; invalid-media path creates and then removes one). Success path resolution
  documented and tested above.
- **Discipline:** no FFmpeg execution anywhere in this file — only copy, probe, and DB
  bookkeeping, matching "no scope creep into `MediaNormalizationQueue` territory."
- **Testing:** all four tests hit real SQLite (`LibraryDatabase`), real filesystem I/O in a
  disposable temp `mediaRoot`, and a real child process (`.cmd` stub through `cmd.exe`) driving
  `MediaProbe.InspectAsync` — no mocks. The "never touch original" test does a genuine SHA-256
  hash + byte-content comparison before/after, on both the success and failure paths.
- One thing I initially wrote and then strengthened during self-review: RED 4 originally only
  exercised the success path. Since the brief explicitly says "(éxito o falla)", I extended it to
  also run the failure path and assert the source file's hash/content survive that path too, then
  re-ran the full suite (`Superado: 79`) to confirm nothing broke.
- No `TODO`/leftover scratch code; `MaxSourceSizeBytes` is `internal` (consistent with the
  existing `InternalsVisibleTo("Renuevo.Presenter.Tests")` in `ProcessRunner.cs`) so the test
  project can reference it directly instead of duplicating the literal.

## Concerns

- **Open question (flagged above, please read before starting Task 6):** the temp directory is
  intentionally left on disk after a successful import, renamed to the real media id, for
  `MediaNormalizationQueue` to consume directly. If Task 6's design instead expects `ImportAsync`
  to have fully cleaned up and expects the queue to re-copy from `sourcePath`, that would be a
  deliberate divergence from this decision and should be reconciled explicitly rather than
  silently reworked.
- No other concerns. Commit is local only; no `git push` was run.

## Commit

```
git add src/Renuevo.Presenter/Ffmpeg/MediaImporter.cs tests/Renuevo.Presenter.Tests/Ffmpeg/MediaImporterTests.cs
git commit -m "feat: import media without touching the original file"
```
(local commit only, not pushed — see exact SHA in the reply to the controller)
