using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace RenuevoPresenter.Host.Windows;

/// <summary>Ventana del operador (normal, maximizada) o de salida (sin borde, fullscreen en su monitor).</summary>
public sealed class WebWindow : Form
{
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };

    private WebWindow()
    {
        Controls.Add(_webView);
        BackColor = Color.Black;
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch (ArgumentException)
        {
            // sin ícono asociado (por ejemplo en tests): el default alcanza
        }
    }

    public static WebWindow Operator(Uri url, CoreWebView2Environment environment)
    {
        var window = new WebWindow
        {
            Text = "Renuevo Presenter",
            WindowState = FormWindowState.Maximized,
        };
        window.Load += async (_, _) => await window.NavigateAsync(url, environment);
        return window;
    }

    public static WebWindow Output(Uri url, CoreWebView2Environment environment, Rectangle bounds, string title)
    {
        var window = new WebWindow
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = bounds,
            ShowInTaskbar = false,
            // la salida siempre por encima de lo que haya en ese monitor
            TopMost = true,
        };
        window.Load += async (_, _) => await window.NavigateAsync(url, environment);
        return window;
    }

    /// <summary>Salida chica y normal (borde, botón de cerrar, en la barra de tareas, sin TopMost) para cuando
    /// su monitor ya no está: así Windows no la deja sin borde y siempre arriba tapando el monitor principal.
    /// Es una ventana nueva y no la de pantalla completa transformada: cambiar ShowInTaskbar de una ventana ya
    /// abierta recrea su handle, y eso puede dejar el WebView2 en negro.</summary>
    public static WebWindow SmallOutput(Uri url, CoreWebView2Environment environment, Rectangle bounds, string title)
    {
        var window = new WebWindow
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.Sizable,
            StartPosition = FormStartPosition.Manual,
            Bounds = bounds,
            ShowInTaskbar = true,
            TopMost = false,
        };
        window.Load += async (_, _) => await window.NavigateAsync(url, environment);
        return window;
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    /// <summary>Muestra u oculta una salida y la deja (o no) por encima de todo, SIN activarla.
    /// Se llama con cada cambio de proyección. `TopMost = …` de WinForms activa la ventana aunque
    /// el valor no cambie: la salida se quedaba con el teclado y el operador dejaba de recibir
    /// teclas (atajos, flechas, escribir en el editor) hasta volver a hacer clic en su ventana.</summary>
    public static void PlaceOutput(Form window, bool visible, bool topMost)
    {
        window.Visible = visible; // sin cambio no hace nada; al reaparecer sí se activa (lo resuelve Program)
        // HWND_TOPMOST / HWND_NOTOPMOST con SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
        SetWindowPos(window.Handle, topMost ? -1 : -2, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    private async Task NavigateAsync(Uri url, CoreWebView2Environment environment)
    {
        await _webView.EnsureCoreWebView2Async(environment);
        _webView.CoreWebView2.Navigate(url.ToString());
    }
}
