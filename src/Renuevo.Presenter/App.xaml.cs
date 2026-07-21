using System.Windows;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter;

public partial class App : System.Windows.Application
{
    public PresentationSession Session { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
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
}
