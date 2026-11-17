using System.Drawing;
using System.Drawing.Drawing2D;

namespace RenuevoPresenter.Host.Windows;

/// <summary>Splash de arranque: logo, nombre y versión sobre el tema oscuro.</summary>
public sealed class SplashForm : Form
{
    private readonly string _version;

    public SplashForm(string version)
    {
        _version = version;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(440, 280);
        BackColor = Color.FromArgb(19, 17, 16);
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // logo: cuadrado naranja redondeado con triángulo de play
        var size = 96;
        var x = (Width - size) / 2;
        var y = 52;
        using var path = RoundedRect(new Rectangle(x, y, size, size), 18);
        using var orange = new SolidBrush(Color.FromArgb(255, 106, 26));
        g.FillPath(orange, path);
        using var dark = new SolidBrush(Color.FromArgb(19, 17, 16));
        using var logoFont = new Font("Segoe UI Black", size * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("R", logoFont, dark, new RectangleF(x, y + 1, size, size), centered);

        using var title = new Font("Segoe UI", 19f, FontStyle.Bold);
        using var white = new SolidBrush(Color.FromArgb(244, 241, 236));
        var text = "Renuevo Presenter";
        var measure = g.MeasureString(text, title);
        g.DrawString(text, title, white, (Width - measure.Width) / 2, y + size + 28);

        using var small = new Font("Segoe UI", 9.5f);
        using var muted = new SolidBrush(Color.FromArgb(163, 155, 144));
        var version = $"v{_version}";
        var versionSize = g.MeasureString(version, small);
        g.DrawString(version, small, muted, (Width - versionSize.Width) / 2, y + size + 66);

        // qué está esperando el arranque (buscar o bajar una actualización)
        var statusSize = g.MeasureString(_status, small);
        g.DrawString(_status, small, orange, (Width - statusSize.Width) / 2, y + size + 90);
    }

    private string _status = "";

    public void SetStatus(string status)
    {
        if (_status != status)
        {
            _status = status;
            Invalidate();
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
