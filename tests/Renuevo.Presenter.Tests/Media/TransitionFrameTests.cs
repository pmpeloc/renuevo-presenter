using Renuevo.Presenter.Media;
using Xunit;

namespace Renuevo.Presenter.Tests.Media;

public sealed class TransitionFrameTests
{
    [Theory]
    [InlineData(-1, 0, 1, 1, 0)]
    [InlineData(0, 0, 1, 1, 0)]
    [InlineData(0.5, 0.5, 0.5, 0.5, 0.5)]
    [InlineData(1, 1, 0, 0, 1)]
    [InlineData(2, 1, 0, 0, 1)]
    public void SmoothClampsAndCrossfades(
        double progress,
        double nextOpacity,
        double currentOpacity,
        double currentVolumeFactor,
        double nextVolumeFactor)
    {
        var frame = TransitionFrame.Smooth(progress);

        Assert.Equal(nextOpacity, frame.NextOpacity, 3);
        Assert.Equal(currentOpacity, frame.CurrentOpacity, 3);
        Assert.Equal(currentVolumeFactor, frame.CurrentVolumeFactor, 3);
        Assert.Equal(nextVolumeFactor, frame.NextVolumeFactor, 3);
    }
}
