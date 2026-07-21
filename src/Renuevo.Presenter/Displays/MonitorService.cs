using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Screen = System.Windows.Forms.Screen;

namespace Renuevo.Presenter.Displays;

public sealed class MonitorService
{
    private const uint NoZOrderOrActivation = 0x0004 | 0x0010;

    public IReadOnlyList<DisplayDescriptor> GetDisplays() =>
        [.. Screen.AllScreens.Select(screen =>
            new DisplayDescriptor(screen.DeviceName, screen.Bounds, screen.Primary))];

    public void Place(Window window, DisplayDescriptor display)
    {
        window.WindowState = WindowState.Normal;
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        var handle = new WindowInteropHelper(window).EnsureHandle();

        if (!SetWindowPos(
                handle,
                nint.Zero,
                display.Bounds.Left,
                display.Bounds.Top,
                display.Bounds.Width,
                display.Bounds.Height,
                NoZOrderOrActivation))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint window,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
