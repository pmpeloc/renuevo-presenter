using System.Drawing;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using RenuevoPresenter.Host.Displays;

namespace RenuevoPresenter.Host.Windows;

/// <summary>Las ventanas de salida (pública y escenario) y su reacción a que se conecten o
/// desconecten monitores con la app abierta. La decisión de qué hacer es pura
/// (<see cref="OutputLayout"/>); acá solo se aplica. Todo corre en el hilo de UI.</summary>
public sealed class OutputWindows
{
    private sealed class Slot
    {
        public WebWindow? Window;
        public OutputWindowState State = OutputWindowState.Absent;
    }

    private readonly Uri _uiBase;
    private readonly CoreWebView2Environment _environment;
    private readonly Func<(string? Public, string? Stage)> _devices;
    private readonly Action<IReadOnlyList<OutputRole>> _missingChanged;
    private readonly Action _restoreFocus;
    private readonly SynchronizationContext _ui;
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 1000 };
    private readonly Dictionary<OutputRole, Slot> _slots = new()
    {
        [OutputRole.Public] = new Slot(),
        [OutputRole.Stage] = new Slot(),
    };
    private bool _outputsOn = true;
    private bool _publicTopMost = true;

    /// <param name="restoreFocus">Se llama tras abrir/mover una salida: mostrar una ventana le roba el teclado al operador.</param>
    public OutputWindows(
        Uri uiBase,
        CoreWebView2Environment environment,
        Func<(string? Public, string? Stage)> devices,
        Action<IReadOnlyList<OutputRole>> missingChanged,
        Action restoreFocus)
    {
        _uiBase = uiBase;
        _environment = environment;
        _devices = devices;
        _missingChanged = missingChanged;
        _restoreFocus = restoreFocus;
        // se construye en el hilo de UI, ya con el contexto de WinForms instalado (la ventana del operador existe)
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("OutputWindows requiere el hilo de UI");
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Reconcile();
        };
    }

    /// <summary>Bounds del monitor público ahora mismo; null si no hay (ventana chica o sin salida).</summary>
    public Rectangle? PublicBounds =>
        _slots[OutputRole.Public].State.Mode == OutputWindowMode.Fullscreen ? _slots[OutputRole.Public].State.Bounds : null;

    public void Start()
    {
        Reconcile();
        // se dispara en otro hilo y varias veces seguidas al conectar un monitor: se agrupa en el hilo de UI
        SystemEvents.DisplaySettingsChanged += (_, _) => _ui.Post(_ =>
        {
            _debounce.Stop();
            _debounce.Start();
        }, null);
    }

    /// <summary>Estado de proyección (APAGADO oculta; el público cede el frente con pptx en vivo). Puede llamarse desde cualquier hilo.</summary>
    public void Apply(bool outputsOn, bool publicTopMost)
    {
        _ui.Post(_ =>
        {
            _outputsOn = outputsOn;
            _publicTopMost = publicTopMost;
            foreach (var role in _slots.Keys)
            {
                Place(role);
            }
        }, null);
    }

    /// <summary>Al cerrar la app: las salidas desaparecen ya (hilo de UI).</summary>
    public void CloseAll()
    {
        _debounce.Stop();
        foreach (var slot in _slots.Values)
        {
            var window = slot.Window;
            slot.Window = null;
            window?.Dispose();
        }
    }

    private void Reconcile()
    {
        var displays = Screen.AllScreens
            .Select(s => new DisplayInfo(s.DeviceName, s.Bounds, s.Primary))
            .ToList();
        var (publicDevice, stageDevice) = _devices();
        var plan = MonitorAssignment.Plan(displays, publicDevice, stageDevice);

        var regainFocus = false;
        foreach (var (role, slot) in _slots)
        {
            var target = plan.Open.FirstOrDefault(p => p.Role == role)?.Display.Bounds;
            var action = OutputLayout.Decide(slot.State, target);
            switch (action.Kind)
            {
                case OutputActionKind.Fullscreen when slot.State.Mode == OutputWindowMode.Fullscreen:
                    // otro monitor (o cambió la resolución): mover alcanza, no cambia el estilo de la ventana
                    slot.Window!.Bounds = action.Bounds;
                    slot.State = OutputWindowState.Fullscreen(action.Bounds);
                    Place(role);
                    regainFocus = true;
                    break;
                case OutputActionKind.Fullscreen:
                    Open(role, slot, WebWindow.Output(Url(role), _environment, action.Bounds, Title(role)), OutputWindowState.Fullscreen(action.Bounds));
                    regainFocus = true;
                    break;
                case OutputActionKind.Small:
                    // queda al frente (sin TopMost) para que el operador la vea y la cierre si quiere
                    var small = OutputLayout.SmallBounds(Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 800, 600));
                    Open(role, slot, WebWindow.SmallOutput(Url(role), _environment, small, Title(role)), OutputWindowState.Small);
                    break;
            }
        }
        _missingChanged(plan.Missing);
        if (regainFocus)
        {
            _restoreFocus();
        }
    }

    private Uri Url(OutputRole role) => new(_uiBase, role == OutputRole.Public ? "/output/public" : "/output/stage");

    private static string Title(OutputRole role) =>
        role == OutputRole.Public ? "Renuevo Presenter — salida pública" : "Renuevo Presenter — escenario";

    // Pasar entre pantalla completa y chica es cambiar de ventana (ver WebWindow.SmallOutput): la proyección
    // vive en el servidor, la ventana nueva muestra lo mismo apenas carga.
    private void Open(OutputRole role, Slot slot, WebWindow window, OutputWindowState state)
    {
        var old = slot.Window;
        // cerrar la chica no cierra la app: la salida se vuelve a crear cuando el monitor reaparezca
        window.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(slot.Window, window))
            {
                slot.Window = null;
                slot.State = OutputWindowState.Absent;
            }
        };
        slot.Window = window;
        slot.State = state;
        window.Show();
        Place(role);
        // después de reemplazarla en el slot: su FormClosed ya no toca el estado
        old?.Close();
    }

    // PlaceOutput y no `TopMost = …`: no debe sacarle el teclado al operador. Una ventana chica nunca es TopMost.
    private void Place(OutputRole role)
    {
        var slot = _slots[role];
        if (slot.Window is null)
        {
            return;
        }
        var fullscreen = slot.State.Mode == OutputWindowMode.Fullscreen;
        var topMost = _outputsOn && fullscreen && (role == OutputRole.Stage || _publicTopMost);
        WebWindow.PlaceOutput(slot.Window, _outputsOn, topMost);
    }
}
