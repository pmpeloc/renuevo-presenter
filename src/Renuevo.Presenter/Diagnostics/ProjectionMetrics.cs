using System.Diagnostics;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;

namespace Renuevo.Presenter.Diagnostics;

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

    public void MeasureChange(Action change, Dispatcher? publicDispatcher, Dispatcher? stageDispatcher)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(change);

        var started = Stopwatch.GetTimestamp();
        change();
        QueueRenderPriorityMeasurement(publicDispatcher, started, elapsed => _publicChangeMilliseconds = elapsed);
        QueueRenderPriorityMeasurement(stageDispatcher, started, elapsed => _stageChangeMilliseconds = elapsed);
    }

    public void RecordStartup(TimeSpan elapsed) => _startupMilliseconds = elapsed.TotalMilliseconds;

    private void QueueRenderPriorityMeasurement(
        Dispatcher? dispatcher,
        long started,
        Action<double> record)
    {
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        dispatcher.BeginInvoke(
            DispatcherPriority.Render,
            new Action(() =>
            {
                if (!_disposed)
                {
                    record(ElapsedMilliseconds(started, Stopwatch.GetTimestamp()));
                }
            }));
    }

    private void OnRendering(object? sender, EventArgs e) => _frames++;

    private void OnGapTimerTick(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        _maxDispatcherDelayMilliseconds = Math.Max(
            _maxDispatcherDelayMilliseconds,
            Math.Max(0, ElapsedMilliseconds(_expectedGapTimestamp, now)));
        _expectedGapTimestamp = now + ToStopwatchTicks(GapInterval);
    }

    private void OnSnapshotTimerTick(object? sender, EventArgs e)
    {
        var now = Stopwatch.GetTimestamp();
        var elapsedSeconds = (now - _lastSnapshotTimestamp) / (double)Stopwatch.Frequency;
        using var process = Process.GetCurrentProcess();

        Snapshot = new(
            process.WorkingSet64,
            _frames / elapsedSeconds,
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

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CompositionTarget.Rendering -= OnRendering;
        _gapTimer.Stop();
        _gapTimer.Tick -= OnGapTimerTick;
        _snapshotTimer.Stop();
        _snapshotTimer.Tick -= OnSnapshotTimerTick;
        SnapshotUpdated = null;
    }
}
