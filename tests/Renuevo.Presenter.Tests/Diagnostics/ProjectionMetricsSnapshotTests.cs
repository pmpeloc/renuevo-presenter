using Renuevo.Presenter.Diagnostics;
using Xunit;

namespace Renuevo.Presenter.Tests.Diagnostics;

public sealed class ProjectionMetricsSnapshotTests
{
    [Fact]
    public void SummaryFormatsMeasuredAndPendingValues()
    {
        var measured = new ProjectionMetricsSnapshot(
            184 * 1024 * 1024,
            59.4,
            18.4,
            10.6,
            22.2,
            1234.4);
        var pending = new ProjectionMetricsSnapshot(0, 0, null, null, 0, null);

        Assert.Equal(
            "RAM 184 MB | UI 59 fps | cambio público 18 ms | escenario 11 ms | pausa UI máx. 22 ms | inicio 1234 ms",
            measured.Summary);
        Assert.Contains("cambio público — | escenario —", pending.Summary);
        Assert.EndsWith("inicio —", pending.Summary);
    }
}
