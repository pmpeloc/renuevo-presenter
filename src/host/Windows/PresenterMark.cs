using System.Drawing;
using System.Drawing.Drawing2D;

namespace RenuevoPresenter.Host.Windows;

/// <summary>
/// Ícono de Renuevo Presenter (la silueta con la netbook) para lo que se dibuja con GDI+.
/// Es el mismo src/ui/public/icons/icon-512.png del celular, embebido en el programa.
/// </summary>
public static class PresenterMark
{
    public static readonly Color Orange = Color.FromArgb(0xFF, 0x6A, 0x1A);

    /// <summary>Dibuja el ícono con las esquinas redondeadas, como el de Windows.</summary>
    public static void Draw(Graphics g, RectangleF bounds)
    {
        using var stream = typeof(PresenterMark).Assembly.GetManifestResourceStream("presenter-icon.png")!;
        using var icon = new Bitmap(stream);
        // reducido primero y pintado como textura: así el borde redondeado sale suave
        using var scaled = new Bitmap((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height));
        using (var s = Graphics.FromImage(scaled))
        {
            s.InterpolationMode = InterpolationMode.HighQualityBicubic;
            s.PixelOffsetMode = PixelOffsetMode.HighQuality;
            s.DrawImage(icon, new Rectangle(Point.Empty, scaled.Size));
        }

        using var brush = new TextureBrush(scaled, WrapMode.TileFlipXY);
        brush.TranslateTransform(bounds.X, bounds.Y);
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(bounds, new SizeF(bounds.Width * 0.44f, bounds.Height * 0.44f));
        g.FillPath(brush, path);
    }
}
