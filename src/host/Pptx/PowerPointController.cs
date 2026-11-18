using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;

namespace RenuevoPresenter.Host.Pptx;

/// <summary>
/// Controla PowerPoint real vía COM: exporta diapositivas a imágenes y maneja
/// el slideshow en vivo (animaciones y videos tal cual) sobre el monitor público.
/// Todo el COM corre en un hilo STA propio.
/// </summary>
public sealed class PowerPointController : IDisposable
{
    private readonly BlockingCollection<Action> _queue = [];
    private readonly Thread _thread;
    private dynamic? _app;
    private dynamic? _showPresentation;
    private dynamic? _showWindow;
    private string? _showPath;
    private string? _showTransition;

    public PowerPointController()
    {
        _thread = new Thread(() =>
        {
            foreach (var action in _queue.GetConsumingEnumerable())
            {
                action();
            }
        })
        {
            IsBackground = true,
            Name = "powerpoint-com",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public static bool IsAvailable() => Type.GetTypeFromProgID("PowerPoint.Application") is not null;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowW(string className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    /// <summary>La ventana principal de PowerPoint no le sirve al operador y su
    /// cierre manual dispara el diálogo de guardar: se oculta a nivel Windows.</summary>
    private static void HideMainPowerPointWindow()
    {
        var hwnd = FindWindowW("PPTFrameClass", null);
        if (hwnd != IntPtr.Zero)
        {
            ShowWindow(hwnd, 0); // SW_HIDE
        }
    }

    private Task<T> RunAsync<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });
        return completion.Task;
    }

    private dynamic App()
    {
        if (_app is null)
        {
            var type = Type.GetTypeFromProgID("PowerPoint.Application")
                ?? throw new InvalidOperationException("PowerPoint no está instalado");
            _app = Activator.CreateInstance(type)!;
        }
        return _app;
    }

    // Instancia propia que se cierra siempre: exportar es esporádico y así no
    // queda un POWERPNT huérfano si el host muere de golpe.
    public Task<int> ExportStillsAsync(string pptxPath, string outDir, int width = 1280) => RunAsync(() =>
    {
        Directory.CreateDirectory(outDir);
        var type = Type.GetTypeFromProgID("PowerPoint.Application")
            ?? throw new InvalidOperationException("PowerPoint no está instalado");
        dynamic app = Activator.CreateInstance(type)!;
        try
        {
            dynamic presentation = app.Presentations.Open(pptxPath, ReadOnly: -1, Untitled: 0, WithWindow: 0);
            try
            {
                presentation.Saved = -1; // nunca preguntar por guardar cambios
                double slideWidth = presentation.PageSetup.SlideWidth;
                double slideHeight = presentation.PageSetup.SlideHeight;
                var height = (int)Math.Round(width * slideHeight / slideWidth);
                int count = presentation.Slides.Count;
                for (var i = 1; i <= count; i++)
                {
                    presentation.Slides[i].Export(Path.Combine(outDir, $"{i}.png"), "PNG", width, height);
                }
                return count;
            }
            finally
            {
                presentation.Close();
            }
        }
        finally
        {
            if (_app is null)
            {
                // sin slideshow activo compartiendo instancia: cerrar del todo
                try
                {
                    app.Quit();
                }
                catch
                {
                }
            }
        }
    });

    /// <summary>Transición elegida por el operador ("fade", "slide", "zoom"): se le pone a cada
    /// diapositiva de la presentación abierta, solo en memoria (el archivo no se toca). Sin
    /// transición elegida quedan las que traiga el archivo.</summary>
    public static void ApplyTransition(dynamic presentation, string? transition)
    {
        int? effect = transition switch
        {
            "fade" => 3849, // ppEffectFadeSmoothly
            "slide" => 3855, // ppEffectPushUp
            "zoom" => 3888, // ppEffectWarpIn
            _ => null,
        };
        if (effect is null)
        {
            return;
        }
        foreach (dynamic slide in presentation.Slides)
        {
            slide.SlideShowTransition.EntryEffect = effect.Value;
        }
    }

    /// <summary>Abre (si hace falta) el slideshow kiosco sobre los límites dados y va a la diapositiva.</summary>
    public Task ShowSlideAsync(string pptxPath, int slideNumber, Rectangle bounds, string? transition = null) => RunAsync<object?>(() =>
    {
        // cambiar la transición con el show abierto lo reabre: las del archivo ya se pisaron en memoria
        if (_showPath != pptxPath || _showWindow is null || _showTransition != transition)
        {
            EndShowCore();
            _showPresentation = App().Presentations.Open(pptxPath, ReadOnly: -1, Untitled: 0, WithWindow: 0);
            _showPresentation!.Saved = -1; // nunca preguntar por guardar cambios
            ApplyTransition(_showPresentation, transition);
            _showTransition = transition;
            dynamic settings = _showPresentation!.SlideShowSettings;
            settings.ShowType = 3; // ppShowTypeKiosk: ni clics ni teclas sobre la ventana; manda el operador
            _showWindow = settings.Run();
            _showPath = pptxPath;
            // la ventana principal puede reaparecer un instante después (sobre todo
            // al cambiar de presentación): se oculta ahora y otra vez enseguida
            HideMainPowerPointWindow();
            Thread.Sleep(350);
            HideMainPowerPointWindow();

            using var graphics = Graphics.FromHwnd(IntPtr.Zero);
            var scale = 72.0 / graphics.DpiY;
            _showWindow!.Left = (float)(bounds.Left * scale);
            _showWindow!.Top = (float)(bounds.Top * scale);
            _showWindow!.Width = (float)(bounds.Width * scale);
            _showWindow!.Height = (float)(bounds.Height * scale);
        }
        _showWindow!.View.GotoSlide(slideNumber);
        // la ventana principal reaparece en la barra de tareas mientras el show
        // avanza: se re-oculta en cada paso, es barato
        HideMainPowerPointWindow();
        return null;
    });

    public Task EndShowAsync() => RunAsync<object?>(() =>
    {
        EndShowCore();
        return null;
    });

    private void EndShowCore()
    {
        try
        {
            _showWindow?.View.Exit();
        }
        catch
        {
            // la ventana pudo cerrarse sola (fin de show); seguir con la limpieza
        }
        try
        {
            if (_showPresentation is not null)
            {
                _showPresentation.Saved = -1; // jamás preguntar por guardar
                _showPresentation.Close();
            }
        }
        catch
        {
        }
        _showWindow = null;
        _showPresentation = null;
        _showPath = null;
        _showTransition = null;
        HideMainPowerPointWindow();
    }

    public void Dispose()
    {
        _queue.Add(() =>
        {
            EndShowCore();
            try
            {
                _app?.Quit();
            }
            catch
            {
            }
            _app = null;
        });
        _queue.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(10));
    }
}
