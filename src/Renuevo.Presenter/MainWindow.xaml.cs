using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Renuevo.Presenter.Diagnostics;
using Renuevo.Presenter.Displays;
using Renuevo.Presenter.Library;
using Renuevo.Presenter.Media;
using Renuevo.Presenter.Outputs;
using Renuevo.Presenter.Presentation;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfRangeBase = System.Windows.Controls.Primitives.RangeBase;
using WpfSelector = System.Windows.Controls.Primitives.Selector;
using WpfTextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;

namespace Renuevo.Presenter;

public partial class MainWindow : Window
{
    private readonly MonitorService _monitorService = new();
    private readonly ProjectionMetrics _metrics;
    private readonly PresentationSession _session;
    private readonly SongLibrary _songLibrary;
    private readonly DispatcherTimer _songSearchTimer;
    private PublicOutputWindow? _publicOutput;
    private StageOutputWindow? _stageOutput;
    private string? _publicOutputDeviceName;
    private string? _stageOutputDeviceName;
    private string _publicCloseStatus = "Cerrada";
    private string _stageCloseStatus = "Cerrada";
    private CancellationTokenSource? _backgroundChangeCancellation;
    private bool _hasBackgroundPlayback;

    public MainWindow()
    {
        InitializeComponent();
        _metrics = new ProjectionMetrics(Dispatcher);
        _metrics.SnapshotUpdated += OnMetricsUpdated;
        MetricsText.Text = _metrics.Snapshot.Summary;
        ContentRendered += OnContentRendered;
        var app = (App)System.Windows.Application.Current;
        _session = app.Session;
        _songLibrary = app.SongLibrary;
        _songSearchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _songSearchTimer.Tick += OnSongSearchTimerTick;
        DataContext = _session;
        SearchSongs();
        RefreshDisplays();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnDisplaySelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        UpdateOpenOutputsButton();

    private void OnSongSearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _songSearchTimer.Stop();
        _songSearchTimer.Start();
    }

    private void OnSongSearchTimerTick(object? sender, EventArgs e)
    {
        _songSearchTimer.Stop();
        SearchSongs();
    }

    private void SearchSongs() => SongResultsListBox.ItemsSource = _songLibrary.Search(SongSearchTextBox.Text);

    private void OnLoadSongNow(object sender, RoutedEventArgs e)
    {
        if (SongResultsListBox.SelectedItem is SongSummary selected && _songLibrary.Find(selected.Id) is SongRecord song)
        {
            _session.Load(PresentationSnapshotBuilder.FromSong(song));
        }

        FocusOperatorSurface();
    }

    private void UpdateOpenOutputsButton() =>
        OpenOutputsButton.IsEnabled = DisplaySelection.CanOpenOutputs(
            PublicDisplayCombo.SelectedItem as DisplayDescriptor,
            StageDisplayCombo.SelectedItem as DisplayDescriptor);

    private void OnOpenOutputs(object sender, RoutedEventArgs e)
    {
        var displays = _monitorService.GetDisplays();
        var publicDisplay = DisplaySelection.Find(
            displays,
            (PublicDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName);
        var stageDisplay = DisplaySelection.Find(
            displays,
            (StageDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName);

        if (!DisplaySelection.CanOpenOutputs(publicDisplay, stageDisplay))
        {
            RefreshDisplays();
            FocusOperatorSurface();
            return;
        }

        if (publicDisplay is not null)
        {
            OpenPublicOutput(publicDisplay);
        }

        if (stageDisplay is not null)
        {
            OpenStageOutput(stageDisplay);
        }

        FocusOperatorSurface();
    }

    private void OpenPublicOutput(DisplayDescriptor display)
    {
        if (_publicOutput is not null &&
            string.Equals(_publicOutputDeviceName, display.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ClosePublicOutput("Cerrada");
        try
        {
            _publicOutput = new PublicOutputWindow(_session);
            _publicOutput.Closed += OnPublicOutputClosed;
            _publicOutput.BackgroundPlayer.PlaybackFailed += OnBackgroundPlaybackFailed;
            _publicOutputDeviceName = display.DeviceName;
            _monitorService.Place(_publicOutput, display);
            _publicOutput.Show();
            ConfigureBackgroundAudio();
            _hasBackgroundPlayback = false;
            PublicStatusText.Text = $"Abierta: {display.DeviceName}";
        }
        catch (Exception exception)
        {
            ClosePublicOutput("No se pudo abrir");
            ShowOutputError("No se pudo abrir la salida pública", exception);
        }
    }

    private void OpenStageOutput(DisplayDescriptor display)
    {
        if (_stageOutput is not null &&
            string.Equals(_stageOutputDeviceName, display.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        CloseStageOutput("Cerrada");
        try
        {
            _stageOutput = new StageOutputWindow(_session);
            _stageOutput.Closed += OnStageOutputClosed;
            _stageOutputDeviceName = display.DeviceName;
            _monitorService.Place(_stageOutput, display);
            _stageOutput.Show();
            StageStatusText.Text = $"Abierta: {display.DeviceName}";
        }
        catch (Exception exception)
        {
            CloseStageOutput("No se pudo abrir");
            ShowOutputError("No se pudo abrir la salida de escenario", exception);
        }
    }

    private void OnPrevious(object sender, RoutedEventArgs e)
    {
        MeasurePresentationChange(_session.MovePrevious);
        FocusOperatorSurface();
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        MeasurePresentationChange(_session.MoveNext);
        FocusOperatorSurface();
    }

    private void OnBlackout(object sender, RoutedEventArgs e)
    {
        _session.SetPublicBlackout(!_session.IsPublicBlackout);
        FocusOperatorSurface();
    }

    private async void OnSelectBackground(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Video MP4 (*.mp4)|*.mp4",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
        {
            FocusOperatorSurface();
            return;
        }

        BackgroundFileText.Text = System.IO.Path.GetFileName(dialog.FileName);
        if (_publicOutput is null)
        {
            BackgroundFileText.Text += " (abra las salidas para reproducir)";
            FocusOperatorSurface();
            return;
        }

        _backgroundChangeCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _backgroundChangeCancellation = cancellation;
        var output = _publicOutput;
        var source = new Uri(dialog.FileName);
        var mode = SmoothTransitionCheckBox.IsChecked == true
            ? BackgroundTransitionMode.Smooth
            : BackgroundTransitionMode.Compatible;
        FocusOperatorSurface();

        try
        {
            ConfigureBackgroundAudio();
            if (_hasBackgroundPlayback)
            {
                await output.BackgroundPlayer.TransitionToAsync(
                    source,
                    mode,
                    TimeSpan.FromMilliseconds(mode == BackgroundTransitionMode.Smooth ? 400 : 800),
                    cancellation.Token);
            }
            else
            {
                await output.BackgroundPlayer.PlayAsync(source, cancellation.Token);
            }

            cancellation.Token.ThrowIfCancellationRequested();
            if (ReferenceEquals(output, _publicOutput))
            {
                _hasBackgroundPlayback = output.BackgroundPlayer.HasOpenMedia;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "No se pudo reproducir el fondo",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            if (ReferenceEquals(_backgroundChangeCancellation, cancellation))
            {
                _backgroundChangeCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private void OnBackgroundAudioChanged(object sender, RoutedEventArgs e) =>
        ConfigureBackgroundAudio();

    private void ConfigureBackgroundAudio()
    {
        if (_publicOutput is not { } output)
        {
            return;
        }

        output.BackgroundPlayer.Volume = VolumeSlider.Value / 100;
        output.BackgroundPlayer.IsMuted = MuteCheckBox.IsChecked != false;
    }

    private void OnBackgroundPlaybackFailed(object? sender, ExceptionEventArgs eventArgs)
    {
        if (_publicOutput is not { } output ||
            !ReferenceEquals(sender, output.BackgroundPlayer))
        {
            return;
        }

        _backgroundChangeCancellation?.Cancel();
        _hasBackgroundPlayback = false;
        System.Windows.MessageBox.Show(
            this,
            eventArgs.ErrorException.Message,
            "Se detuvo el fondo",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private void FocusOperatorSurface()
    {
        Activate();
        OperatorSurface.Focus();
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (HasInteractiveFocus())
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
                MeasurePresentationChange(_session.MovePrevious);
                break;
            case Key.Right:
            case Key.Space:
                MeasurePresentationChange(_session.MoveNext);
                break;
            case Key.B:
                _session.SetPublicBlackout(!_session.IsPublicBlackout);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void MeasurePresentationChange(Func<bool> change) =>
        _metrics.MeasureChange(change);

    private void OnContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnContentRendered;
        _metrics.RecordStartup(((App)System.Windows.Application.Current).CompleteStartupMeasurement());
    }

    private void OnMetricsUpdated(ProjectionMetricsSnapshot snapshot) =>
        MetricsText.Text = snapshot.Summary;

    private void OnCopyMetrics(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(_metrics.Snapshot.Summary);
            CopyMetricsButton.ToolTip = "Resumen copiado";
        }
        catch (ExternalException)
        {
            CopyMetricsButton.ToolTip = "El portapapeles está ocupado; intente otra vez";
        }
    }

    private static bool HasInteractiveFocus()
    {
        for (var element = Keyboard.FocusedElement as DependencyObject;
             element is not null;
             element = element is Visual or System.Windows.Media.Media3D.Visual3D
                 ? VisualTreeHelper.GetParent(element)
                 : LogicalTreeHelper.GetParent(element))
        {
            if (element is WpfButtonBase or WpfRangeBase or WpfSelector or WpfTextBoxBase)
            {
                return true;
            }
        }

        return false;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted)
        {
            Dispatcher.BeginInvoke(RefreshDisplays);
        }
    }

    private void RefreshDisplays()
    {
        var publicSelection = (PublicDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName;
        var stageSelection = (StageDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName;
        var displays = _monitorService.GetDisplays();
        var externalDisplays = displays.Where(display => !display.IsPrimary).ToArray();

        PublicDisplayCombo.ItemsSource = externalDisplays;
        StageDisplayCombo.ItemsSource = externalDisplays;
        PublicDisplayCombo.SelectedItem = DisplaySelection.Find(externalDisplays, publicSelection);
        StageDisplayCombo.SelectedItem = DisplaySelection.Find(externalDisplays, stageSelection);

        if (_publicOutputDeviceName is { } publicDeviceName)
        {
            var assignedDisplay = DisplaySelection.Find(displays, publicDeviceName);
            if (assignedDisplay is null)
            {
                ClosePublicOutput("Pantalla desconectada");
            }
            else if (_publicOutput is { } publicOutput)
            {
                try
                {
                    _monitorService.Place(publicOutput, assignedDisplay);
                }
                catch (Exception exception)
                {
                    ClosePublicOutput("No se pudo recolocar");
                    ShowOutputError("No se pudo recolocar la salida pública", exception);
                }
            }
        }

        if (_stageOutputDeviceName is { } stageDeviceName)
        {
            var assignedDisplay = DisplaySelection.Find(displays, stageDeviceName);
            if (assignedDisplay is null)
            {
                CloseStageOutput("Pantalla desconectada");
            }
            else if (_stageOutput is { } stageOutput)
            {
                try
                {
                    _monitorService.Place(stageOutput, assignedDisplay);
                }
                catch (Exception exception)
                {
                    CloseStageOutput("No se pudo recolocar");
                    ShowOutputError("No se pudo recolocar la salida de escenario", exception);
                }
            }
        }
    }

    private void ShowOutputError(string title, Exception exception) =>
        System.Windows.MessageBox.Show(
            this,
            exception.Message,
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Error);

    private void ClosePublicOutput(string status)
    {
        _backgroundChangeCancellation?.Cancel();
        if (_publicOutput is null)
        {
            _publicOutputDeviceName = null;
            PublicStatusText.Text = status;
            UpdateOpenOutputsButton();
            return;
        }

        _publicCloseStatus = status;
        _publicOutput.Close();
    }

    private void CloseStageOutput(string status)
    {
        if (_stageOutput is null)
        {
            _stageOutputDeviceName = null;
            StageStatusText.Text = status;
            UpdateOpenOutputsButton();
            return;
        }

        _stageCloseStatus = status;
        _stageOutput.Close();
    }

    private void OnPublicOutputClosed(object? sender, EventArgs e)
    {
        if (sender is not PublicOutputWindow output || !ReferenceEquals(output, _publicOutput))
        {
            return;
        }

        output.Closed -= OnPublicOutputClosed;
        output.BackgroundPlayer.PlaybackFailed -= OnBackgroundPlaybackFailed;
        _backgroundChangeCancellation?.Cancel();
        _publicOutput = null;
        _publicOutputDeviceName = null;
        _hasBackgroundPlayback = false;
        PublicStatusText.Text = _publicCloseStatus;
        _publicCloseStatus = "Cerrada";
        UpdateOpenOutputsButton();
    }

    private void OnStageOutputClosed(object? sender, EventArgs e)
    {
        if (sender is not StageOutputWindow output || !ReferenceEquals(output, _stageOutput))
        {
            return;
        }

        output.Closed -= OnStageOutputClosed;
        _stageOutput = null;
        _stageOutputDeviceName = null;
        StageStatusText.Text = _stageCloseStatus;
        _stageCloseStatus = "Cerrada";
        UpdateOpenOutputsButton();
    }

    protected override void OnClosed(EventArgs e)
    {
        _songSearchTimer.Stop();
        _songSearchTimer.Tick -= OnSongSearchTimerTick;
        ContentRendered -= OnContentRendered;
        _metrics.SnapshotUpdated -= OnMetricsUpdated;
        _metrics.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        ClosePublicOutput("Cerrada");
        CloseStageOutput("Cerrada");
        base.OnClosed(e);
    }
}
