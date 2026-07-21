using Renuevo.Presenter.Diagnostics;
using Xunit;

namespace Renuevo.Presenter.Tests.Diagnostics;

public sealed class ProjectionMetricsSnapshotTests
{
    [Fact]
    public void FramesPerSecondUsesTheObservedInterval()
    {
        Assert.Equal(60, ProjectionMetricMath.FramesPerSecond(90, TimeSpan.FromSeconds(1.5)), 3);
        Assert.Equal(0, ProjectionMetricMath.FramesPerSecond(1, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(1_000, 950, 0, 1_050)]
    [InlineData(1_000, 1_250, 250, 1_350)]
    public void DispatcherDelayClampsAndReanchors(
        long expected,
        long observed,
        double delayMilliseconds,
        long nextExpected)
    {
        var sample = ProjectionMetricMath.DispatcherDelay(expected, observed, 100, 1_000);

        Assert.Equal(delayMilliseconds, sample.DelayMilliseconds);
        Assert.Equal(nextExpected, sample.NextExpectedTimestamp);
    }

    [Fact]
    public void SummaryFormatsMeasuredAndPendingValues()
    {
        var measured = new ProjectionMetricsSnapshot(
            184 * 1024 * 1024,
            59.4,
            18.4,
            22.2,
            1234.4);
        var pending = new ProjectionMetricsSnapshot(0, 0, null, 0, null);

        Assert.Equal(
            "RAM 184 MB | UI 59 fps | cambio UI WPF 18 ms | pausa UI máx. 22 ms | inicio 1234 ms",
            measured.Summary);
        Assert.Contains("cambio UI WPF —", pending.Summary);
        Assert.EndsWith("inicio —", pending.Summary);
    }
}
