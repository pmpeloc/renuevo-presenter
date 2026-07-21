using System.ComponentModel;
using System.Windows;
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
        BlackoutLayer.Visibility = session.IsPublicBlackout ? Visibility.Visible : Visibility.Collapsed;
        session.PropertyChanged += OnSessionPropertyChanged;
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PresentationSession.IsPublicBlackout))
        {
            BlackoutLayer.Visibility = _session.IsPublicBlackout ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _session.PropertyChanged -= OnSessionPropertyChanged;
        base.OnClosed(e);
    }
}
