namespace Renuevo.Presenter.Presentation;

public sealed record PresentationItemSnapshot(
    Guid Id,
    int Revision,
    IReadOnlyList<SlideSnapshot> Slides);
