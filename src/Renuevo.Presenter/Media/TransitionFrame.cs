namespace Renuevo.Presenter.Media;

public readonly record struct TransitionFrame(
    double NextOpacity,
    double CurrentOpacity,
    double CurrentVolumeFactor,
    double NextVolumeFactor)
{
    public static TransitionFrame Smooth(double progress)
    {
        var value = Math.Clamp(progress, 0, 1);
        return new(value, 1 - value, 1 - value, value);
    }
}
