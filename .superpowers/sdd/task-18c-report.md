# Task 18c report — lock `LibraryDatabase.Connection` access for thread-safety

## Status

Fixed. The confirmed race (`.superpowers/sdd/task-18-report.md`, "Flake 2") between
`MediaNormalizationQueue`'s background loop thread and the UI/test thread, both calling into the
single shared `SqliteConnection` with no synchronization, is now serialized behind a lock. Full
suite stable across 10/10 repeated runs (88/88 each), `MediaNormalizationQueueTests` stable across
10/10 filtered runs (7/7 each).

## Fix design

Added one property to `LibraryDatabase`:

```csharp
public object ConnectionLock { get; } = new();
```

Every method in `SongLibrary`, `PlaylistLibrary`, `BibleLibrary`, and `MediaLibrary` that touches
`_database.Connection` now wraps its **entire body** (not just `CreateCommand()`) in
`lock (_database.ConnectionLock) { ... }`. Methods that run a transaction spanning multiple
commands (`PlaylistLibrary.Reorder`, `BibleLibrary.Import`) hold the lock for the whole
`BeginTransaction`-through-`Commit` span. `PlaylistLibrary.AddItem` (read-next-position then
insert) and every `MediaLibrary` method that writes both `ffmpeg_jobs` and `media` in one call
(`MarkJobRunning`, `CompleteMasterJob`, `FailJob`, `RequeueInterruptedJob`,
`ResetRunningJobsToQueued`) hold the lock across both commands as a single atomic-from-the-lock's-
perspective span, so another thread can never observe/interleave a command between them.

`lock` on `Monitor` is reentrant per-thread in C#, so `PlaylistLibrary.Find` calling its private
`FindItems` helper (which also takes the same lock) while already holding it from `Find` is safe,
not a deadlock — documented with a comment at both call sites.

## Methods wrapped, by file (exhaustive)

**`src/Renuevo.Presenter/Library/LibraryDatabase.cs`**
- Added `public object ConnectionLock { get; } = new();` (schema-creation code in the constructor
  was left unwrapped — it runs before any other thread has a reference to the object, so there is
  no concurrent access to guard there).

**`src/Renuevo.Presenter/Library/SongLibrary.cs`** — 5 methods:
- `Create`
- `Find`
- `Search`
- `Update`
- `Delete`

(`ReadRecord`, `Normalize`, `SerializePayload` are private/static and never touch
`_database.Connection` directly — no lock needed.)

**`src/Renuevo.Presenter/Library/PlaylistLibrary.cs`** — 8 methods:
- `Create`
- `List`
- `Find` (wraps the whole method including its call into `FindItems`)
- `FindItems` (private; also locks itself — reentrant, safe even called standalone in future)
- `AddItem` (both the position-lookup command and the insert command in one lock span)
- `RemoveItem`
- `Reorder` (whole transaction — `BeginTransaction` through `Commit` — in one lock span)
- `Delete`

**`src/Renuevo.Presenter/Library/BibleLibrary.cs`** — 4 methods:
- `Import` (whole transaction — both `INSERT` commands and `Commit` — in one lock span)
- `ListVersions`
- `ListBooks`
- `FindVerses`

**`src/Renuevo.Presenter/Library/MediaLibrary.cs`** — 10 methods:
- `Create`
- `EnqueueJob`
- `NextQueuedJob`
- `MarkJobRunning` (both the job-state update and the conditional media-status update in one span)
- `CompleteMasterJob` (both updates in one span)
- `FailJob` (both updates in one span)
- `RequeueInterruptedJob` (both updates in one span)
- `Find`
- `List`
- `ResetRunningJobsToQueued` (both updates in one span)

(`ReadMedia`, `ReadJob`, `ParseTimestamp` are private/static and never touch
`_database.Connection` — no lock needed.)

Verified exhaustively via `grep -n "_database.Connection"` across all four files after the edit:
every single occurrence sits inside a `lock (_database.ConnectionLock)` block — no unguarded touch
remains.

## `MediaNormalizationQueue.cs` coverage

Read in full. It never touches `_database.Connection`/`LibraryDatabase` directly — it only calls
public `MediaLibrary` methods (`NextQueuedJob`, `MarkJobRunning`, `FailJob`, `CompleteMasterJob`,
`RequeueInterruptedJob`), all of which are now locked at their own entry points. No changes needed
in this file.

## Nesting / deadlock risk investigation

Checked every caller of the four library classes across `src/`:
`MainWindow.xaml.cs`, `App.xaml.cs`, `Ffmpeg/MediaImporter.cs`,
`Import/FreeShow/FreeShowImportPreview.cs` (no `MediaLibrary`/library-class usage found there —
grep returned no matches), `Ffmpeg/MediaNormalizationQueue.cs`.

- `MediaImporter.ImportAsync` calls `library.Create(...)` then `library.EnqueueJob(...)` as two
  separate, sequential top-level calls (not nested inside one already-held lock) — no risk.
- `MediaNormalizationQueue.ProcessJobAsync` calls `_library.MarkJobRunning(...)`, then later
  (after an `await ProcessRunner.RunAsync(...)`/`await MediaProbe.InspectAsync(...)`) calls one of
  `_library.CompleteMasterJob`/`FailJob`/`RequeueInterruptedJob`. Each of these is a separate call
  into `MediaLibrary` that acquires and releases `ConnectionLock` internally before returning —
  `MediaNormalizationQueue` itself never holds the lock across an `await`, so there is no
  "spawn a task and wait on it while holding the lock" pattern anywhere.
- `PlaylistLibrary.Find` calling `FindItems` (private, same class, same thread, same lock object)
  is the only same-thread nested-lock case found. `lock`/`Monitor.Enter` is reentrant per thread in
  C#, so this re-enters cleanly with no deadlock — confirmed both by reasoning and by the green
  `PlaylistLibraryTests` results below (pre-existing tests for `Find` still pass).
- No method in any of the four classes calls into another one of the four classes (no
  `SongLibrary` method calls `PlaylistLibrary`, etc.), so there is no cross-class nested-lock
  scenario to worry about beyond the intra-class case above.

No deadlock risk found; no re-entrant workaround beyond the standard C# `lock` reentrancy was
needed.

## TDD

### New test: `LibraryDatabaseConcurrencyTests.ConcurrentOperationsAcrossAllFourLibrariesCompleteWithoutExceptionsOrCorruption`

`tests/Renuevo.Presenter.Tests/Library/LibraryDatabaseConcurrencyTests.cs` (new file). Shares one
`LibraryDatabase` across `SongLibrary`, `PlaylistLibrary`, `BibleLibrary`, `MediaLibrary`
instances, then runs 16 concurrent `Task.Run` workers × 50 iterations each, round-robining across
8 different operation shapes hitting all four classes (song create/find/search, playlist
add-item/remove-item/list/find, media create→enqueue→mark-running→complete→find/list/next-queued,
bible list-books/find-verses/list-versions). Asserts `Task.WhenAll` completes without throwing,
then asserts every created song/media row is still findable and the total song count matches
exactly the number of successful creates (proves absence of both thrown exceptions and silent data
loss/corruption, not just "it didn't crash").

### RED (before the fix — pre-fix code, `ConnectionLock` property added but unused)

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~LibraryDatabaseConcurrencyTests
```

Run 8 times in a row: **5/8 failed**, reproducing the exact symptoms from the investigation
report (`.superpowers/sdd/task-18-report.md`, "Flake 2"):

- Run 4: `System.NullReferenceException` at `Microsoft.Data.Sqlite.SqliteConnection.Close()`,
  thrown from `LibraryDatabase.Dispose()` during test teardown.
- Run 6: `System.ArgumentOutOfRangeException` at `System.Collections.Generic.List`1.RemoveAt` inside
  `Microsoft.Data.Sqlite.SqliteConnection.RemoveCommand`, thrown from `SqliteCommand.Dispose()`
  inside `PlaylistLibrary.AddItem` mid-test (not at teardown), aggregated together with the same
  `NullReferenceException` in `Close()` at teardown (two failures surfaced by one `Task.WhenAll`).
- Run 7, Run 8: same `NullReferenceException` in `SqliteConnection.Close()` at teardown.
- Runs 1, 2, 3, 5: passed (consistent with the pre-existing report's characterization of this race
  as probabilistic, not deterministic).

This is real, reliable RED evidence for this specific new test (not just a reference to the prior
session's report) — reproduced the two exact exception types/call sites named in the investigation
in 5 of 8 runs.

### GREEN (after the fix)

Same filtered command, run 15 times in a row: **15/15 clean**, 1/1 passed every time, no
exceptions, no assertion failures.

## Repeated full-suite verification (fresh, this session, after the fix)

```
dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false
  → Compilación correcta. 0 Advertencias, 0 Errores.
```

Full suite, run 10 times in a row:

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false
```

**10/10 clean at 88/88** every run (87 pre-existing + 1 new `LibraryDatabaseConcurrencyTests` test).
Zero `SqliteConnection`-internal exceptions, zero timeouts, zero flakiness of any kind across all
10 runs — a clear improvement over the pre-fix baseline (investigation report: 4/5 and 13/15 clean
in the equivalent pre-fix repeated-run batches, with `SqliteConnection`-internal failures in the
remainder).

`MediaNormalizationQueueTests` filtered, run 10 times in a row:

```
dotnet test tests/Renuevo.Presenter.Tests/Renuevo.Presenter.Tests.csproj --configuration Release --no-build --no-restore --disable-build-servers -m:1 -nodeReuse:false --filter FullyQualifiedName~MediaNormalizationQueueTests
```

**10/10 clean at 7/7** every run.

## `git diff --check` / `git status`

```
git diff --check
  → only the pre-existing benign LF→CRLF autocrlf notice on modified files (exit code 0, no actual
    whitespace-error lines).

git status --short (before commit)
  →  M src/Renuevo.Presenter/Library/BibleLibrary.cs
     M src/Renuevo.Presenter/Library/LibraryDatabase.cs
     M src/Renuevo.Presenter/Library/MediaLibrary.cs
     M src/Renuevo.Presenter/Library/PlaylistLibrary.cs
     M src/Renuevo.Presenter/Library/SongLibrary.cs
     ?? tests/Renuevo.Presenter.Tests/Library/LibraryDatabaseConcurrencyTests.cs
```

## Files changed

- `src/Renuevo.Presenter/Library/LibraryDatabase.cs` — added `ConnectionLock` property.
- `src/Renuevo.Presenter/Library/SongLibrary.cs` — locked all 5 public methods.
- `src/Renuevo.Presenter/Library/PlaylistLibrary.cs` — locked all 8 methods (6 public + `FindItems`
  private helper), including the `Reorder` transaction span.
- `src/Renuevo.Presenter/Library/BibleLibrary.cs` — locked all 4 public methods, including the
  `Import` transaction span.
- `src/Renuevo.Presenter/Library/MediaLibrary.cs` — locked all 10 public methods.
- `tests/Renuevo.Presenter.Tests/Library/LibraryDatabaseConcurrencyTests.cs` — new stress test
  (RED reproduced against pre-fix code, GREEN stable post-fix).

## Concerns

1. **This lock serializes all DB access across all four library classes**, which is the correct
   and simplest fix per CLAUDE.md ("no agregar capas... preferir BCL"), but it does mean that once
   Task 8 (UI, not yet built) reads the library from the WPF dispatcher thread while
   `MediaNormalizationQueue`'s background loop is mid-write, the UI thread will block briefly
   (microseconds-to-low-milliseconds, given SQLite operations here are simple single-row
   reads/writes) rather than running concurrently. This is the expected, intended cost of
   correctness for this bug and was explicitly named as option (a) in the original investigation's
   recommendation; not a new concern, just noting it's now realized.
2. `LibraryDatabase`'s constructor (schema creation, `PRAGMA journal_mode=WAL`) was intentionally
   left unlocked — it runs synchronously before the constructor returns and before any other code
   can obtain a reference to the `LibraryDatabase` instance or its `ConnectionLock`, so there is no
   concurrent-access window to protect there.
3. No changes were made to `MediaNormalizationQueue.cs` itself — it was already correctly
   structured to never hold any lock across an `await`, so no deadlock-avoidance rework was needed
   there.

## Commit

Local only, no `git push`:

```
fea52b9 fix: lock LibraryDatabase.Connection access for thread-safety
```

`git status --short` after the commit shows only this report file (untracked, gitignored,
controller-managed) remaining — nothing else outstanding.
