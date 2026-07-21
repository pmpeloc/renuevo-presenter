using System.Drawing;
using Renuevo.Presenter.Displays;
using Xunit;

namespace Renuevo.Presenter.Tests.Displays;

public sealed class DisplaySelectionTests
{
    private static readonly DisplayDescriptor Primary =
        new("DISPLAY1", new Rectangle(0, 0, 1920, 1080), true);
    private static readonly DisplayDescriptor Public =
        new("DISPLAY2", new Rectangle(1920, 0, 1920, 1080), false);

    [Fact]
    public void FindsConfiguredExternalDisplay()
    {
        var result = DisplaySelection.Find([Primary, Public], "DISPLAY2");

        Assert.Equal(Public, result);
    }

    [Fact]
    public void MissingDisplayDoesNotFallBackToPrimary()
    {
        var result = DisplaySelection.Find([Primary, Public], "MISSING");

        Assert.Null(result);
    }

    [Fact]
    public void PrimaryDisplayCannotBeUsedAsOutput()
    {
        var result = DisplaySelection.Find([Primary, Public], "DISPLAY1");

        Assert.Null(result);
    }

    [Fact]
    public void OutputsCanOpenIndependentlyButCannotShareDisplay()
    {
        var stage = new DisplayDescriptor("DISPLAY3", new Rectangle(3840, 0, 1920, 1080), false);

        Assert.False(DisplaySelection.CanOpenOutputs(null, null));
        Assert.True(DisplaySelection.CanOpenOutputs(Public, null));
        Assert.True(DisplaySelection.CanOpenOutputs(null, stage));
        Assert.True(DisplaySelection.CanOpenOutputs(Public, stage));
        Assert.False(DisplaySelection.CanOpenOutputs(Public, new DisplayDescriptor("display2", Public.Bounds, false)));
    }
}
