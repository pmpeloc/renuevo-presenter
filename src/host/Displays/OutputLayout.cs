using System.Drawing;

namespace RenuevoPresenter.Host.Displays;

public enum OutputWindowMode
{
    Absent,
    Fullscreen,
    Small,
}

/// <summary>Cómo está hoy una ventana de salida (Absent = no existe / fue cerrada).</summary>
public sealed record OutputWindowState(OutputWindowMode Mode, Rectangle Bounds)
{
    public static readonly OutputWindowState Absent = new(OutputWindowMode.Absent, Rectangle.Empty);
    public static readonly OutputWindowState Small = new(OutputWindowMode.Small, Rectangle.Empty);

    public static OutputWindowState Fullscreen(Rectangle bounds) => new(OutputWindowMode.Fullscreen, bounds);
}

public enum OutputActionKind
{
    None,
    /// <summary>Abrir (si no existe) o mover a pantalla completa sin borde en Bounds.</summary>
    Fullscreen,
    /// <summary>Pasar a ventana chica normal en el monitor principal (su monitor desapareció).</summary>
    Small,
}

public sealed record OutputAction(OutputActionKind Kind, Rectangle Bounds = default);

public static class OutputLayout
{
    private const int SmallWidth = 480;
    private const int SmallHeight = 270;
    private const int Margin = 20;

    // `target` = bounds del monitor que el plan nuevo le asigna a la salida (null si no hay).
    public static OutputAction Decide(OutputWindowState current, Rectangle? target)
    {
        if (target is { } bounds)
        {
            return current.Mode == OutputWindowMode.Fullscreen && current.Bounds == bounds
                ? new OutputAction(OutputActionKind.None)
                : new OutputAction(OutputActionKind.Fullscreen, bounds);
        }
        // sin monitor: solo una ventana a pantalla completa hay que sacarla de encima
        return current.Mode == OutputWindowMode.Fullscreen
            ? new OutputAction(OutputActionKind.Small)
            : new OutputAction(OutputActionKind.None);
    }

    /// <summary>Esquina superior izquierda del área de trabajo del monitor principal (sin tapar la barra de tareas).</summary>
    public static Rectangle SmallBounds(Rectangle primaryWorkArea)
    {
        var width = Math.Min(SmallWidth, primaryWorkArea.Width);
        var height = Math.Min(SmallHeight, primaryWorkArea.Height);
        var x = primaryWorkArea.X + Math.Min(Margin, primaryWorkArea.Width - width);
        var y = primaryWorkArea.Y + Math.Min(Margin, primaryWorkArea.Height - height);
        return new Rectangle(x, y, width, height);
    }
}
