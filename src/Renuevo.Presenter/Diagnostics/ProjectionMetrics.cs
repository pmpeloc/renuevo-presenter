using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Renuevo.Presenter.Diagnostics;

public static class ProjectionMetricMath
{
    public static double FramesPerSecond(int frames, TimeSpan elapsed) =>
        frames <= 0 || elapsed <= TimeSpan.Zero ? 0 : frames / elapsed.TotalSeconds;

    public static (double DelayMilliseconds, long NextExpectedTimestamp) DispatcherDelay(
        long expectedTimestamp,
        long observedTimestamp,
        long intervalTimestampTicks,
        long timestampFrequency) =>
        (
            Math.Max(0, (observedTimestamp - expectedTimestamp) * 1000d / timestampFrequency),
            observedTimestamp + intervalTimestampTicks
        );
}

public sealed record ProjectionMetricsSnapshot(
    long WorkingSetBytes,
    double FramesPerSecond,
    double? PublicChangeMilliseconds,
    double? StageChangeMilliseconds,
    double MaxDispatcherDelayMilliseconds,
    double? StartupMilliseconds)
{
    public string Summary =>
        $"RAM {Format(WorkingSetBytes / 1024d / 1024d)} MB | " +
        $"UI {Format(FramesPerSecond)} fps | " +
        $"cambio público {Format(PublicChangeMilliseconds, " ms")} | " +
        $"escenario {Format(StageChangeMilliseconds, " ms")} | " +
        $"pausa UI máx. {Format(MaxDispatcherDelayMilliseconds)} ms | " +
        $"inicio {Format(StartupMilliseconds, " ms")}";

    private static string Format(double value) =>
        value.ToString("0", CultureInfo.InvariantCulture);

    private static string Format(double? value, string suffix) =>
        value is null ? "—" : Format(value.Value) + suffix;
}

public sealed class ProjectionMetrics : IDisposable
{
    private static readonly TimeSpan GapInterval = TimeSpan.FromMilliseconds(100);
    private readonly DispatcherTimer _gapTimer;
    private readonly DispatcherTimer _snapshotTimer;
    private long _expectedGapTimestamp;
    private long _lastSnapshotTimestamp;
    private int _frames;
    private double _maxDispatcherDelayMilliseconds;
    private double? _publicChangeMilliseconds;
    private double? _stageChangeMilliseconds;
    private double? _startupMilliseconds;
    private PendingRenderingMeasurement? _pendingPublicMeasurement;
    private PendingRenderingMeasurement? _pendingStageMeasurement;
    private bool _disposed;

    public ProjectionMetrics(Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);

        var now = Stopwatch.GetTimestamp();
        _expectedGapTimestamp = now + ToStopwatchTicks(GapInterval);
        _lastSnapshotTimestamp = now;
        Snapshot = new(0, 0, null, null, 0, null);

        _gapTimer = new(DispatcherPriority.Background, dispatcher) { Interval = GapInterval };
        _gapTimer.Tick += OnGapTimerTick;
        _snapshotTimer = new(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _snapshotTimer.Tick += OnSnapshotTimerTick;
        CompositionTarget.Rendering += OnRendering;
        _gapTimer.Start();
        _snapshotTimer.Start();
    }

    public ProjectionMetricsSnapshot Snapshot { get; private set; }

    public event Action<ProjectionMetricsSnapshot>? SnapshotUpdated;

    public void MeasureChange(Func<bool> change, Window? publicWindow, Window? stageWindow)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(change);

        CancelPendingMeasurements();
        _publicChangeMilliseconds = null;
        _stageChangeMilliseconds = null;
        var started = Stopwatch.GetTimestamp();
        if (!change())
        {
            return;
        }

        _pendingPublicMeasurement = PendingRenderingMeasurement.Start(
            publicWindow,
            started,
            elapsed =>
            {
                _publicChangeMilliseconds = elapsed;
                _pendingPublicMeasurement = null;
            });
        _pendingStageMeasurement = PendingRenderingMeasurement.Start(
            stageWindow,
            started,
            elapsed =>
            {
                _stageChangeMilliseconds = elapsed;
                _pendingStageMeasurement = null;
            });
    }

    public void RecordStartup(TimeSpan elapsed) => _startupMilliseconds = elapsed.TotalMilliseconds;

    private void OnRendering(object? sender, EventArgs e) => _frames++;

    private void OnGapTimerTick(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var sample = ProjectionMetricMath.DispatcherDelay(
            _expectedGapTimestamp,
            now,
            ToStopwatchTicks(GapInterval),
            Stopwatch.Frequency);
        _maxDispatcherDelayMilliseconds = Math.Max(
            _maxDispatcherDelayMilliseconds,
            sample.DelayMilliseconds);
        _expectedGapTimestamp = sample.NextExpectedTimestamp;
    }

    private void OnSnapshotTimerTick(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        using var process = Process.GetCurrentProcess();

        Snapshot = new(
            process.WorkingSet64,
            ProjectionMetricMath.FramesPerSecond(
                _frames,
                Stopwatch.GetElapsedTime(_lastSnapshotTimestamp, now)),
            _publicChangeMilliseconds,
            _stageChangeMilliseconds,
            _maxDispatcherDelayMilliseconds,
            _startupMilliseconds);
        _frames = 0;
        _lastSnapshotTimestamp = now;
        SnapshotUpdated?.Invoke(Snapshot);
    }

    private static long ToStopwatchTicks(TimeSpan elapsed) =>
        (long)(elapsed.TotalSeconds * Stopwatch.Frequency);

    private static double ElapsedMilliseconds(long started, long finished) =>
        (finished - started) * 1000d / Stopwatch.Frequency;

    private void CancelPendingMeasurements()
    {
        _pendingPublicMeasurement?.Dispose();
        _pendingPublicMeasurement = null;
        _pendingStageMeasurement?.Dispose();
        _pendingStageMeasurement = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancelPendingMeasurements();
        CompositionTarget.Rendering -= OnRendering;
        _gapTimer.Stop();
        _gapTimer.Tick -= OnGapTimerTick;
        _snapshotTimer.Stop();
        _snapshotTimer.Tick -= OnSnapshotTimerTick;
        SnapshotUpdated = null;
    }

    private sealed class PendingRenderingMeasurement : IDisposable
    {
        private readonly long _started;
        private Window? _window;
        private Action<double>? _record;

        private PendingRenderingMeasurement(Window window, long started, Action<double> record)
        {
            _window = window;
            _started = started;
            _record = record;
            CompositionTarget.Rendering += OnRendering;
            window.Closed += OnWindowClosed;
        }

        public static PendingRenderingMeasurement? Start(
            Window? window,
            long started,
            Action<double> record) =>
            window is { IsLoaded: true }
                ? new PendingRenderingMeasurement(window, started, record)
                : null;

        private void OnRendering(object? sender, EventArgs e)
        {
            var window = _window;
            var record = _record;
            var shouldRecord = window is { IsLoaded: true };
            Dispose();

            if (shouldRecord)
            {
                record!(ElapsedMilliseconds(_started, Stopwatch.GetTimestamp()));
            }
        }

        private void OnWindowClosed(object? sender, EventArgs e) => Dispose();

        public void Dispose()
        {
            if (_window is not { } window)
            {
                return;
            }

            CompositionTarget.Rendering -= OnRendering;
            window.Closed -= OnWindowClosed;
            _window = null;
            _record = null;
        }
    }
}
