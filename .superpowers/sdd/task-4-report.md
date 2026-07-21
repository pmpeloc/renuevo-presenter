# Task 4 report: safe display selection and placement

## Status

Implemented the pure display model/selector and the concrete WPF/WinForms monitor edge. No interface, dependency injection, mocks, or non-native dependency was added.

## TDD evidence

- RED: `dotnet test --no-restore --disable-build-servers --filter FullyQualifiedName~DisplaySelectionTests -m:1 -nodeReuse:false` failed with `CS0234`/`CS0246` because `Renuevo.Presenter.Displays` and `DisplayDescriptor` did not exist.
- GREEN: the same filtered command passed 3/3 tests after adding only `DisplayDescriptor` and `DisplaySelection`.
- Full suite: `dotnet test --no-restore --disable-build-servers -m:1 -nodeReuse:false` passed 13/13 tests.
- Build: `dotnet build --no-restore --disable-build-servers -m:1 -nodeReuse:false` completed with 0 warnings and 0 errors.

## DPI and window placement decisions

- `Screen.AllScreens` remains at the concrete Windows edge and is mapped directly to `DisplayDescriptor` values.
- `Place` sets `WindowState.Normal`, calls `WindowInteropHelper.EnsureHandle()` without showing the window, and moves that hidden HWND to the target origin in physical pixels with `SetWindowPos` (`SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER`). Its return value is checked and a `Win32Exception` preserves the native error.
- Only after that move does it obtain `PresentationSource.FromVisual(window).CompositionTarget.TransformFromDevice`, so the matrix belongs to the target monitor even in a mixed-DPI topology.
- Both physical-pixel corners of `Screen.Bounds` are converted through that DPI transform before assigning WPF `Left`, `Top`, `Width`, and `Height`. There is no fixed 96-DPI assumption.
- A missing WPF DPI transform fails explicitly; the code never substitutes a primary or other monitor.

## Files

- `src/Renuevo.Presenter/Displays/DisplayDescriptor.cs`
- `src/Renuevo.Presenter/Displays/DisplaySelection.cs`
- `src/Renuevo.Presenter/Displays/MonitorService.cs`
- `tests/Renuevo.Presenter.Tests/Displays/DisplaySelectionTests.cs`

## Review and concerns

- Safety review confirmed that missing and primary configured device names both return `null`; selection has no fallback path.
- Independent review found that the initial DPI transform belonged to the HWND's creation monitor. This Important issue was fixed with the hidden physical move described above; no second DPI interop or visible `Show()` was added.
- Re-review confirmed the mixed-DPI issue resolved and reported no remaining Critical or Important issues.
- The physical `Screen`/`Window` integration was compile-reviewed only, as required; no hardware monitor topology was available for an automated placement check.
- The first sandboxed SDK run stalled during build-server startup. Subsequent runs used the native `--disable-build-servers`, single-node options and completed normally.
