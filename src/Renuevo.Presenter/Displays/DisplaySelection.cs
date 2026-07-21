namespace Renuevo.Presenter.Displays;

public static class DisplaySelection
{
    public static bool CanOpenOutputs(
        DisplayDescriptor? publicDisplay,
        DisplayDescriptor? stageDisplay) =>
        (publicDisplay is not null || stageDisplay is not null) &&
        !string.Equals(publicDisplay?.DeviceName, stageDisplay?.DeviceName, StringComparison.OrdinalIgnoreCase);

    public static DisplayDescriptor? Find(
        IEnumerable<DisplayDescriptor> displays,
        string? deviceName) =>
        displays.FirstOrDefault(display =>
            !display.IsPrimary &&
            string.Equals(display.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
}
