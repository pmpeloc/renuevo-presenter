using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Library;

public sealed record SongSection(string Key, string Label, IReadOnlyList<SlideSnapshot> Slides);
