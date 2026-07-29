using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Library;

public sealed record SlideGridCard(int AbsoluteIndex, SlideSnapshot Slide);

public sealed record SlideGridSection(string? Key, string? Label, IReadOnlyList<SlideGridCard> Cards);
