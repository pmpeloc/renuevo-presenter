using System.Drawing;
using RenuevoPresenter.Host.Displays;

namespace RenuevoPresenter.Host.Tests.Displays;

public class MonitorAssignmentTests
{
    private static DisplayInfo Primary => new(@"\\.\DISPLAY1", new Rectangle(0, 0, 1920, 1080), IsPrimary: true);
    private static DisplayInfo Second => new(@"\\.\DISPLAY2", new Rectangle(1920, 0, 1920, 1080), IsPrimary: false);
    private static DisplayInfo Third => new(@"\\.\DISPLAY3", new Rectangle(3840, 0, 1280, 720), IsPrimary: false);

    [Fact]
    public void WithoutConfig_TwoMonitors_PublicOnSecondary_StageNotOpened()
    {
        var plan = MonitorAssignment.Plan([Primary, Second], publicDevice: null, stageDevice: null);

        var placement = Assert.Single(plan.Open);
        Assert.Equal(OutputRole.Public, placement.Role);
        Assert.Equal(Second.DeviceName, placement.Display.DeviceName);
        Assert.Empty(plan.Missing);
    }

    [Fact]
    public void WithoutConfig_ThreeMonitors_PublicAndStageOnSecondaries()
    {
        var plan = MonitorAssignment.Plan([Primary, Second, Third], publicDevice: null, stageDevice: null);

        Assert.Equal(2, plan.Open.Count);
        Assert.Equal(Second.DeviceName, plan.Open.Single(p => p.Role == OutputRole.Public).Display.DeviceName);
        Assert.Equal(Third.DeviceName, plan.Open.Single(p => p.Role == OutputRole.Stage).Display.DeviceName);
        Assert.Empty(plan.Missing);
    }

    [Fact]
    public void ConfiguredDevicesPresent_ArePlacedAsConfigured()
    {
        var plan = MonitorAssignment.Plan([Primary, Second, Third], publicDevice: Third.DeviceName, stageDevice: Second.DeviceName);

        Assert.Equal(Third.DeviceName, plan.Open.Single(p => p.Role == OutputRole.Public).Display.DeviceName);
        Assert.Equal(Second.DeviceName, plan.Open.Single(p => p.Role == OutputRole.Stage).Display.DeviceName);
        Assert.Empty(plan.Missing);
    }

    [Fact]
    public void ConfiguredStageMissing_PublicOpens_StageReportedMissing()
    {
        var plan = MonitorAssignment.Plan([Primary, Second], publicDevice: Second.DeviceName, stageDevice: Third.DeviceName);

        var placement = Assert.Single(plan.Open);
        Assert.Equal(OutputRole.Public, placement.Role);
        Assert.Equal(OutputRole.Stage, Assert.Single(plan.Missing));
    }

    [Fact]
    public void SingleMonitor_NothingOpens_PublicReportedMissing()
    {
        var plan = MonitorAssignment.Plan([Primary], publicDevice: null, stageDevice: null);

        Assert.Empty(plan.Open);
        Assert.Equal(OutputRole.Public, Assert.Single(plan.Missing));
    }
}
