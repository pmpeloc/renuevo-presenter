using System.Drawing;
using System.Drawing.Drawing2D;
using RenuevoPresenter.Host.Windows;

namespace RenuevoPresenter.Host.Tests.Windows;

public class PresenterMarkTests
{
    // La pantalla de arranque muestra el mismo ícono que Windows y el celular: silueta blanca
    // sobre naranja, con las esquinas redondeadas y en el lugar que se le pide.
    [Fact]
    public void Draw_PaintsTheIconInsideItsBounds()
    {
        using var canvas = new Bitmap(120, 130);
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.Black);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PresenterMark.Draw(g, new RectangleF(10, 20, 96, 96));
        }

        var black = Color.Black.ToArgb();
        Assert.Equal(black, canvas.GetPixel(5, 60).ToArgb());
        Assert.Equal(black, canvas.GetPixel(110, 60).ToArgb());
        foreach (var (x, y) in new[] { (11, 21), (104, 21), (11, 114), (104, 114) })
            Assert.Equal(black, canvas.GetPixel(x, y).ToArgb());

        // arriba a la derecha es fondo naranja; el cuerpo, abajo a la izquierda, es blanco
        Assert.Equal(PresenterMark.Orange.ToArgb(), canvas.GetPixel(90, 40).ToArgb());
        var pixels = from x in Enumerable.Range(10, 96) from y in Enumerable.Range(20, 96) select canvas.GetPixel(x, y).ToArgb();
        Assert.InRange(pixels.Count(p => p == Color.White.ToArgb()), 1000, 5000);
    }
}
