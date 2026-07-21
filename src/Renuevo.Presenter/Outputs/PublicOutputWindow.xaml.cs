using System.ComponentModel;
using System.Windows;
using Renuevo.Presenter.Media;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Outputs;

public partial class PublicOutputWindow : Window
{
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
