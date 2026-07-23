# Task 22 — Lock shared Connection access in queue test helpers

## Finding addressed

Important finding from the final whole-branch review: `ReadJobState`, `ReadJobAttempts`, and
`ForceFailJobToThrow` in `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs`
called `_database.Connection.CreateCommand()` directly, without taking
`_database.ConnectionLock`, while polled/invoked from the foreground test thread concurrently
with `MediaNormalizationQueue`'s background loop using the same shared `SqliteConnection` (under
the lock, via `MediaLibrary`). This reintroduced, in test code only, the exact
"one shared `SqliteConnection`, two threads, no synchronization" pattern previously investigated
in `.superpowers/sdd/task-18-report.md` ("Flake 2") and fixed cross-cuttingly in
`.superpowers/sdd/task-18c-report.md`.

## Fix

Wrapped the body of all three helpers in `lock (_database.ConnectionLock) { ... }`, matching the
exact style already used throughout `src/Renuevo.Presenter/Library/MediaLibrary.cs` (e.g.
`Create`, `EnqueueJob`):

- `ReadJobState(Guid jobId)`
- `ReadJobAttempts(Guid jobId)`
- `ForceFailJobToThrow(Guid jobId)`

## Full pass of the file

Re-checked the entire file for any other unlocked `_database.Connection`/`Connection` access
beyond the three named helpers. None found — those were the only three call sites in
`MediaNormalizationQueueTests.cs` (confirmed by grepping for `.Connection.CreateCommand` after
the edit: all three matches now sit inside the new `lock` blocks).

## Repo-wide check

Grepped `tests/` for `.Connection.CreateCommand` outside library classes. Besides the file above,
matches were found in:

- `tests/Renuevo.Presenter.Tests/Library/LibraryDatabaseTests.cs`
- `tests/Renuevo.Presenter.Tests/Library/MediaLibraryTests.cs`
- `tests/Renuevo.Presenter.Tests/Library/SongLibraryTests.cs`
- `tests/Renuevo.Presenter.Tests/Library/PlaylistLibraryTests.cs`
- `tests/Renuevo.Presenter.Tests/Library/BibleLibraryTests.cs`

All five are purely synchronous, single-threaded tests: none construct or start a
`MediaNormalizationQueue` (or any other background loop/thread), confirmed by grepping each for
`Queue`, `Thread`, `Task.Run`, `BackgroundLoop`, and `async Task` — no matches in any of them.
There is no concurrent background thread that could race their direct `Connection` access, so per
the task's guidance ("a test that never runs alongside any background thread doesn't need the
lock just for consistency's sake"), these were left unchanged. No additional genuine
concurrent-access gaps were found beyond the three named helpers.

## Verification

- Build: `dotnet build RenuevoPresenter.slnx --configuration Release --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false` → **Compilación correcta, 0 errores, 0 advertencias.**
- Filtered suite (`--filter FullyQualifiedName~MediaNormalizationQueueTests`), run 5 times in a row:
  - Run 1: 7/7 passed
  - Run 2: 7/7 passed
  - Run 3: 7/7 passed
  - Run 4: 7/7 passed
  - Run 5: 7/7 passed
- Full suite, run twice:
  - Pass 1: 89/89 passed
  - Pass 2: 89/89 passed
- `git diff --check`: clean (no output).
- `git status --short` before commit: only
  `tests/Renuevo.Presenter.Tests/Ffmpeg/MediaNormalizationQueueTests.cs` modified.

## Commit

`7d4c845 fix: lock shared Connection access in queue test helpers` — local commit only, on branch
`stage3-media-library`, worktree `C:/Users/pmpel/projects/renuevo-presenter-stage3`. **No `git
push` performed.**

## Concerns / pending

None. The fix is scoped exactly to the three named helpers; the repo-wide sweep found no other
genuine concurrent-access gaps to close.
