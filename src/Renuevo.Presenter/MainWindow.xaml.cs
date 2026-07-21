using Microsoft.Win32;
using System.Windows;
using System.Windows.Input;
using Renuevo.Presenter.Displays;
using Renuevo.Presenter.Outputs;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter;

public partial class MainWindow : Window
{
    private readonly MonitorService _monitorService = new();
    private readonly PresentationSession _session;
    private PublicOutputWindow? _publicOutput;
    private StageOutputWindow? _stageOutput;
    private string? _publicOutputDeviceName;
    private string? _stageOutputDeviceName;

    public MainWindow()
    {
        InitializeComponent();
        _session = ((App)System.Windows.Application.Current).Session;
        DataContext = _session;
        RefreshDisplays();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OnDisplaySelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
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
            return;
        }

        ClosePublicOutput("Cerrada");
        CloseStageOutput("Cerrada");

        try
        {
            _publicOutput = new PublicOutputWindow(_session);
            _monitorService.Place(_publicOutput, publicDisplay);
            _publicOutput.Show();
            _publicOutputDeviceName = publicDisplay.DeviceName;
            PublicStatusText.Text = $"Abierta: {publicDisplay.DeviceName}";

            _stageOutput = new StageOutputWindow(_session);
            _monitorService.Place(_stageOutput, stageDisplay);
            _stageOutput.Show();
            _stageOutputDeviceName = stageDisplay.DeviceName;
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
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => _session.MovePrevious();

    private void OnNext(object sender, RoutedEventArgs e) => _session.MoveNext();

    private void OnBlackout(object sender, RoutedEventArgs e) =>
        _session.SetPublicBlackout(!_session.IsPublicBlackout);

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left:
                _session.MovePrevious();
                break;
            case Key.Right:
            case Key.Space:
                _session.MoveNext();
                break;
            case Key.B:
                _session.SetPublicBlackout(!_session.IsPublicBlackout);
                break;
            default:
                return;
        }

        e.Handled = true;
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
        _publicOutput?.Close();
        _publicOutput = null;
        _publicOutputDeviceName = null;
        PublicStatusText.Text = status;
    }

    private void CloseStageOutput(string status)
    {
        _stageOutput?.Close();
        _stageOutput = null;
        _stageOutputDeviceName = null;
        StageStatusText.Text = status;
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        ClosePublicOutput("Cerrada");
        CloseStageOutput("Cerrada");
        base.OnClosed(e);
    }
}
