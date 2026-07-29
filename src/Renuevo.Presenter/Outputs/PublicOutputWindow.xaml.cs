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
        ApplyTextCleared();
        ApplyBackgroundCleared();
        session.PropertyChanged += OnSessionPropertyChanged;
    }

    public BackgroundPlayer BackgroundPlayer { get; }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PresentationSession.IsPublicBlackout):
                ApplyBlackout();
                break;
            case nameof(PresentationSession.IsPublicTextCleared):
                ApplyTextCleared();
                break;
            case nameof(PresentationSession.IsPublicBackgroundCleared):
                ApplyBackgroundCleared();
                break;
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

    // Purely visual, unlike ApplyBlackout above: never touches BackgroundPlayer, so the
    // background keeps playing in memory while its layer is hidden.
    private void ApplyTextCleared() =>
        TextLayer.Visibility = _session.IsPublicTextCleared ? Visibility.Collapsed : Visibility.Visible;

    private void ApplyBackgroundCleared() =>
        BackgroundLayer.Visibility = _session.IsPublicBackgroundCleared ? Visibility.Collapsed : Visibility.Visible;

    protected override void OnClosed(EventArgs e)
    {
        _session.PropertyChanged -= OnSessionPropertyChanged;
        BackgroundPlayer.Dispose();
        base.OnClosed(e);
    }
}
