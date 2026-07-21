namespace Renuevo.Presenter.Displays;

public static class DisplaySelection
{
    public static DisplayDescriptor? Find(
        IEnumerable<DisplayDescriptor> displays,
        string? deviceName) =>
        displays.FirstOrDefault(display =>
            !display.IsPrimary &&
            string.Equals(display.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
}
