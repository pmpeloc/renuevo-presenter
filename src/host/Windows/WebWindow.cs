using System.Drawing;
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

    private async Task NavigateAsync(Uri url, CoreWebView2Environment environment)
    {
        await _webView.EnsureCoreWebView2Async(environment);
        _webView.CoreWebView2.Navigate(url.ToString());
    }
}
