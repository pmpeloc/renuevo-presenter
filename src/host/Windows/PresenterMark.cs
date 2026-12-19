using System.Drawing;
using System.Drawing.Drawing2D;

namespace RenuevoPresenter.Host.Windows;

/// <summary>
/// Sello de Renuevo Presenter (identidad de la familia Renuevo, dirección E «Síntesis»):
/// cuadrado redondeado con la esquina superior derecha en punta, naranja, con tres líneas
/// de letra blancas. Misma geometría que src/ui/public/brand/presenter-mark.svg (viewBox 120).
/// </summary>
public static class PresenterMark
{
    public static readonly Color Orange = Color.FromArgb(0xFF, 0x6A, 0x2B);

    /// <summary>Contorno del sello escalado a <paramref name="bounds"/>.</summary>
    public static GraphicsPath CreateSeal(RectangleF bounds)
    {
        PointF P(float x, float y) => new(bounds.X + x * bounds.Width / 120f, bounds.Y + y * bounds.Height / 120f);

        // M24 0 H120 V96 C120 109 109 120 96 120 H24 C11 120 0 109 0 96 V24 C0 11 11 0 24 0 Z
        var path = new GraphicsPath();
        path.AddLine(P(24, 0), P(120, 0));
        path.AddLine(P(120, 0), P(120, 96));
        path.AddBezier(P(120, 96), P(120, 109), P(109, 120), P(96, 120));
        path.AddLine(P(96, 120), P(24, 120));
        path.AddBezier(P(24, 120), P(11, 120), P(0, 109), P(0, 96));
        path.AddLine(P(0, 96), P(0, 24));
        path.AddBezier(P(0, 24), P(0, 11), P(11, 0), P(24, 0));
        path.CloseFigure();
        return path;
    }

    /// <summary>Dibuja el sello completo (fondo naranja y líneas blancas).</summary>
    public static void Draw(Graphics g, RectangleF bounds)
    {
        using var seal = CreateSeal(bounds);
        using var orange = new SolidBrush(Orange);
        g.FillPath(orange, seal);

        // las líneas del SVG pasan por translate(60 60) scale(1.3) translate(-62 -62)
        var unit = bounds.Width / 120f;
        PointF L(float x, float y) => new(bounds.X + (60 + 1.3f * (x - 62)) * unit, bounds.Y + (60 + 1.3f * (y - 62)) * unit);
        using var pen = new Pen(Color.White, 6 * 1.3f * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, L(46, 52), L(80, 52));
        g.DrawLine(pen, L(46, 63), L(74, 63));
        g.DrawLine(pen, L(46, 74), L(64, 74));
    }
}
