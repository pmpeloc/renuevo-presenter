using System.ComponentModel;
using System.Windows;
using Renuevo.Presenter.Media;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Outputs;

public partial class PublicOutputWindow : Window
{
    // Deben coincidir con PublicOutputWindow.xaml (Grid 1920x1080, filas/columnas 8*/84*/8*,
    // TextBlock FontSize/MaxHeight). Compartidas con PresentationSnapshotBuilder para medir
    // si un versículo entra en una diapositiva sin duplicar estos valores a mano.
    internal const double CanvasWidth = 1920;
    internal const double SafeAreaMarginRatio = 0.08;
    internal const double SafeAreaWidth = CanvasWidth * (1 - (2 * SafeAreaMarginRatio));
    internal const double SlideFontSize = 80;
    internal const double SlideMaxTextHeight = 384;

    private readonly PresentationSession _session;

    public PublicOutputWindow(PresentationSession session)
    {
        InitializeComponent();
        _session = session;
        DataContext = session;
        BackgroundPlayer = new BackgroundPlayer(VideoLayerA, VideoLayerB);
        ApplyBlackout();
        session.PropertyChanged += OnSessionPropertyChanged;
    }

    public BackgroundPlayer BackgroundPlayer { get; }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PresentationSession.IsPublicBlackout))
        {
            ApplyBlackout();
        }
    }

    private void ApplyBlackout()
    {
        if (_session.IsPublicBlackout)
        {
            BackgroundPlayer.Pause();
            BlackoutLayer.Visibility = Visibility.Visible;
            return;
        }

        BlackoutLayer.Visibility = Visibility.Collapsed;
        BackgroundPlayer.Resume();
    }

    protected override void OnClosed(EventArgs e)
    {
        _session.PropertyChanged -= OnSessionPropertyChanged;
        BackgroundPlayer.Dispose();
        base.OnClosed(e);
    }
}
