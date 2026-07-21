using System.Windows;
using System.Windows.Threading;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Outputs;

public partial class StageOutputWindow : Window
{
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public StageOutputWindow(PresentationSession session)
    {
        InitializeComponent();
        DataContext = session;
        UpdateClock();
        _clockTimer.Tick += OnClockTick;
        _clockTimer.Start();
    }

    private void OnClockTick(object? sender, EventArgs e) => UpdateClock();

    private void UpdateClock() => ClockText.Text = DateTime.Now.ToString("HH:mm");

    protected override void OnClosed(EventArgs e)
    {
        _clockTimer.Stop();
        _clockTimer.Tick -= OnClockTick;
        base.OnClosed(e);
    }
}
