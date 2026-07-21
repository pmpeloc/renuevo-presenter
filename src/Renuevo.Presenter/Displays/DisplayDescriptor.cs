using System.Drawing;

namespace Renuevo.Presenter.Displays;

public sealed record DisplayDescriptor(string DeviceName, Rectangle Bounds, bool IsPrimary);
