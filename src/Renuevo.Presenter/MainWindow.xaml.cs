using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Renuevo.Presenter.Diagnostics;
using Renuevo.Presenter.Displays;
using Renuevo.Presenter.Media;
using Renuevo.Presenter.Outputs;
using Renuevo.Presenter.Presentation;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfSelector = System.Windows.Controls.Primitives.Selector;
using WpfTextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;

namespace Renuevo.Presenter;

public partial class MainWindow : Window
{
    private readonly MonitorService _monitorService = new();
    private readonly ProjectionMetrics _metrics;
    private readonly PresentationSession _session;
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
        _session = ((App)System.Windows.Application.Current).Session;
        DataContext = _session;
        RefreshDisplays();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnDisplaySelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        UpdateOpenOutputsButton();

    private void UpdateOpenOutputsButton() =>
        OpenOutputsButton.IsEnabled =
            PublicDisplayCombo.SelectedItem is DisplayDescriptor publicDisplay &&
            StageDisplayCombo.SelectedItem is DisplayDescriptor stageDisplay &&
            !string.Equals(publicDisplay.DeviceName, stageDisplay.DeviceName, StringComparison.OrdinalIgnoreCase);

    private void OnOpenOutputs(object sender, RoutedEventArgs e)
    {
        var displays = _monitorService.GetDisplays();
        var publicDisplay = DisplaySelection.Find(
            displays,
            (PublicDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName);
        var stageDisplay = DisplaySelection.Find(
            displays,
            (StageDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName);

        if (publicDisplay is null ||
            stageDisplay is null ||
            string.Equals(publicDisplay.DeviceName, stageDisplay.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            RefreshDisplays();
            FocusOperatorSurface();
            return;
        }

        ClosePublicOutput("Cerrada");
        CloseStageOutput("Cerrada");

        try
        {
            _publicOutput = new PublicOutputWindow(_session);
            _publicOutput.Closed += OnPublicOutputClosed;
            _publicOutputDeviceName = publicDisplay.DeviceName;
            _monitorService.Place(_publicOutput, publicDisplay);
            _publicOutput.Show();
            ConfigureBackgroundAudio();
            _hasBackgroundPlayback = false;
            PublicStatusText.Text = $"Abierta: {publicDisplay.DeviceName}";

            _stageOutput = new StageOutputWindow(_session);
            _stageOutput.Closed += OnStageOutputClosed;
            _stageOutputDeviceName = stageDisplay.DeviceName;
            _monitorService.Place(_stageOutput, stageDisplay);
            _stageOutput.Show();
            StageStatusText.Text = $"Abierta: {stageDisplay.DeviceName}";
        }
        catch (Exception exception)
        {
            ClosePublicOutput("No se pudo abrir");
            CloseStageOutput("No se pudo abrir");
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "No se pudieron abrir las salidas",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        FocusOperatorSurface();
    }

    private void OnPrevious(object sender, RoutedEventArgs e)
    {
        MeasurePresentationChange(() => { _session.MovePrevious(); });
        FocusOperatorSurface();
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        MeasurePresentationChange(() => { _session.MoveNext(); });
        FocusOperatorSurface();
    }

    private void OnBlackout(object sender, RoutedEventArgs e)
    {
        MeasurePresentationChange(() => _session.SetPublicBlackout(!_session.IsPublicBlackout));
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

            _hasBackgroundPlayback = true;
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

        Action? change = e.Key switch
        {
            Key.Left => () => { _session.MovePrevious(); },
            Key.Right or Key.Space => () => { _session.MoveNext(); },
            Key.B => () => _session.SetPublicBlackout(!_session.IsPublicBlackout),
            _ => null
        };

        if (change is null)
        {
            return;
        }

        MeasurePresentationChange(change);

        e.Handled = true;
    }

    private void MeasurePresentationChange(Action change) =>
        _metrics.MeasureChange(change, _publicOutput?.Dispatcher, _stageOutput?.Dispatcher);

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
            if (element is WpfButtonBase or WpfSelector or WpfTextBoxBase)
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

        if (_publicOutputDeviceName is not null &&
            DisplaySelection.Find(displays, _publicOutputDeviceName) is null)
        {
            ClosePublicOutput("Pantalla desconectada");
        }

        if (_stageOutputDeviceName is not null &&
            DisplaySelection.Find(displays, _stageOutputDeviceName) is null)
        {
            CloseStageOutput("Pantalla desconectada");
        }
    }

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
        ContentRendered -= OnContentRendered;
        _metrics.SnapshotUpdated -= OnMetricsUpdated;
        _metrics.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        ClosePublicOutput("Cerrada");
        CloseStageOutput("Cerrada");
        base.OnClosed(e);
    }
}
