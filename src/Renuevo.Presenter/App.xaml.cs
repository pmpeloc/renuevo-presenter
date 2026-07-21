using System.Diagnostics;
using System.Windows;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter;

public partial class App : System.Windows.Application
{
    private readonly Stopwatch _startupStopwatch = new();

    public PresentationSession Session { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        _startupStopwatch.Start();
        base.OnStartup(e);
        Session.Load(new PresentationItemSnapshot(
            Guid.NewGuid(),
            1,
            [
                new("v1-1", "Santo, santo, santo"),
                new("v1-2", "Dios omnipotente"),
                new("c-1", "Tu gloria llena este lugar")
            ]));
    }

    internal TimeSpan CompleteStartupMeasurement()
    {
        _startupStopwatch.Stop();
        return _startupStopwatch.Elapsed;
    }
}
