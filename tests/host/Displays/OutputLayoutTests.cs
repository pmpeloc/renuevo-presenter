using System.Drawing;
using RenuevoPresenter.Host.Displays;

namespace RenuevoPresenter.Host.Tests.Displays;

public class OutputLayoutTests
{
    private static readonly Rectangle Second = new(1920, 0, 1920, 1080);
    private static readonly Rectangle Third = new(3840, 0, 1280, 720);

    [Fact]
    public void NoWindow_MonitorPresent_OpensFullscreen()
    {
        var action = OutputLayout.Decide(OutputWindowState.Absent, Second);

        Assert.Equal(new OutputAction(OutputActionKind.Fullscreen, Second), action);
    }

    [Fact]
    public void NoWindow_NoMonitor_DoesNothing()
    {
        Assert.Equal(OutputActionKind.None, OutputLayout.Decide(OutputWindowState.Absent, null).Kind);
    }

    [Fact]
    public void Fullscreen_SameBounds_DoesNothing()
    {
        var action = OutputLayout.Decide(OutputWindowState.Fullscreen(Second), Second);

        Assert.Equal(OutputActionKind.None, action.Kind);
    }

    [Fact]
    public void Fullscreen_MonitorMovedOrResized_MovesToNewBounds()
    {
        var action = OutputLayout.Decide(OutputWindowState.Fullscreen(Second), Third);

        Assert.Equal(new OutputAction(OutputActionKind.Fullscreen, Third), action);
    }

    [Fact]
    public void Fullscreen_MonitorGone_BecomesSmallWindow()
    {
        var action = OutputLayout.Decide(OutputWindowState.Fullscreen(Second), null);

        Assert.Equal(OutputActionKind.Small, action.Kind);
    }

    [Fact]
    public void Small_MonitorStillGone_DoesNothing()
    {
        Assert.Equal(OutputActionKind.None, OutputLayout.Decide(OutputWindowState.Small, null).Kind);
    }

    [Fact]
    public void Small_MonitorReappears_GoesFullscreenThere()
    {
        var action = OutputLayout.Decide(OutputWindowState.Small, Second);

        Assert.Equal(new OutputAction(OutputActionKind.Fullscreen, Second), action);
    }

    [Fact]
    public void SmallBounds_AreAtTopLeftOfPrimaryWorkArea_WithMargin()
    {
        var bounds = OutputLayout.SmallBounds(new Rectangle(0, 40, 1920, 1000));

        Assert.Equal(new Rectangle(20, 60, 480, 270), bounds);
    }

    [Fact]
    public void SmallBounds_ClampedToTinyWorkArea()
    {
        var bounds = OutputLayout.SmallBounds(new Rectangle(0, 0, 300, 200));

        Assert.True(new Rectangle(0, 0, 300, 200).Contains(bounds));
    }
}
