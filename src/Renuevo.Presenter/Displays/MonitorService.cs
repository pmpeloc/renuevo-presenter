using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Screen = System.Windows.Forms.Screen;

namespace Renuevo.Presenter.Displays;

public sealed class MonitorService
{
    private const uint PositionOnly = 0x0001 | 0x0004 | 0x0010;

    public IReadOnlyList<DisplayDescriptor> GetDisplays() =>
        [.. Screen.AllScreens.Select(screen =>
            new DisplayDescriptor(screen.DeviceName, screen.Bounds, screen.Primary))];

    public void Place(Window window, DisplayDescriptor display)
    {
        window.WindowState = WindowState.Normal;
        var handle = new WindowInteropHelper(window).EnsureHandle();

        // ponytail: one Win32 move is required for target-monitor DPI; replace if WPF exposes an equivalent API.
        if (!SetWindowPos(
                handle,
                nint.Zero,
                display.Bounds.Left,
                display.Bounds.Top,
                0,
                0,
                PositionOnly))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var transform = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformFromDevice
            ?? throw new InvalidOperationException("The window has no DPI transform.");
        var topLeft = transform.Transform(
            new System.Windows.Point(display.Bounds.Left, display.Bounds.Top));
        var bottomRight = transform.Transform(
            new System.Windows.Point(display.Bounds.Right, display.Bounds.Bottom));

        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.Left = topLeft.X;
        window.Top = topLeft.Y;
        window.Width = bottomRight.X - topLeft.X;
        window.Height = bottomRight.Y - topLeft.Y;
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
