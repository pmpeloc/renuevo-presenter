using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RenuevoPresenter.Host.Windows;

namespace RenuevoPresenter.Host.Tests.Windows;

public class WebWindowTests
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(IntPtr hwnd, int index);

    private static bool IsTopMost(Form window) => (GetWindowLongW(window.Handle, -20) & 0x8) != 0; // GWL_EXSTYLE, WS_EX_TOPMOST

    // Reporte del dueño: después de Limpiar (o de cualquier cambio de proyección) el operador "no
    // deja usar el teclado". Con cada cambio el host volvía a poner la salida por encima de todo
    // con `TopMost = …`, que además ACTIVA la ventana: la salida se quedaba con el teclado.
    [Fact]
    public void PlaceOutput_NeverTakesTheKeyboardFromTheOperator()
    {
        OnStaThread(() =>
        {
            using var op = new Form { Text = "operador" };
            using var output = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                TopMost = true,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(0, 0, 200, 120),
            };
            op.Show();
            output.Show();
            op.Activate();
            Application.DoEvents();
            Assert.Equal(op.Handle, GetActiveWindow());

            // cada cambio de proyección repite esto, cambie algo o no
            WebWindow.PlaceOutput(output, visible: true, topMost: true);
            Application.DoEvents();
            Assert.Equal(op.Handle, GetActiveWindow());
            Assert.True(IsTopMost(output));

            // PowerPoint en vivo: la salida cede el frente; con Limpiar lo recupera
            WebWindow.PlaceOutput(output, visible: true, topMost: false);
            Application.DoEvents();
            Assert.Equal(op.Handle, GetActiveWindow());
            Assert.False(IsTopMost(output));
            WebWindow.PlaceOutput(output, visible: true, topMost: true);
            Application.DoEvents();
            Assert.Equal(op.Handle, GetActiveWindow());
            Assert.True(IsTopMost(output));

            // salidas apagadas
            WebWindow.PlaceOutput(output, visible: false, topMost: false);
            Assert.False(output.Visible);
        });
    }

    private static void OnStaThread(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
