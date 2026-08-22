using System.Drawing;

namespace RenuevoPresenter.Host.Displays;

public enum OutputRole
{
    Public,
    Stage,
}

public sealed record DisplayInfo(string DeviceName, Rectangle Bounds, bool IsPrimary);

public sealed record OutputPlacement(OutputRole Role, DisplayInfo Display);

public sealed record MonitorPlan(IReadOnlyList<OutputPlacement> Open, IReadOnlyList<OutputRole> Missing);

public static class MonitorAssignment
{
    // Un dispositivo configurado que no está conectado se reporta como faltante:
    // nunca se reasigna en silencio a otro monitor.
    public static MonitorPlan Plan(IReadOnlyList<DisplayInfo> displays, string? publicDevice, string? stageDevice)
    {
        var open = new List<OutputPlacement>();
        var missing = new List<OutputRole>();
        var secondaries = displays.Where(d => !d.IsPrimary).ToList();

        Resolve(OutputRole.Public, publicDevice, fallback: secondaries.ElementAtOrDefault(0), reportIfNoFallback: true);
        Resolve(OutputRole.Stage, stageDevice, fallback: secondaries.ElementAtOrDefault(1), reportIfNoFallback: false);

        return new MonitorPlan(open, missing);

        void Resolve(OutputRole role, string? configured, DisplayInfo? fallback, bool reportIfNoFallback)
        {
            if (configured is not null)
            {
                var display = displays.FirstOrDefault(d => d.DeviceName == configured);
                if (display is null)
                {
                    missing.Add(role);
                }
                else
                {
                    open.Add(new OutputPlacement(role, display));
                }
            }
            else if (fallback is not null)
            {
                open.Add(new OutputPlacement(role, fallback));
            }
            else if (reportIfNoFallback)
            {
                missing.Add(role);
            }
        }
    }
}
