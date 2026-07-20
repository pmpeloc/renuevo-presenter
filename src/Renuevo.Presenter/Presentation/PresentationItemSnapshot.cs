namespace Renuevo.Presenter.Presentation;

public sealed record PresentationItemSnapshot
{
    public PresentationItemSnapshot(Guid id, int revision, IReadOnlyList<SlideSnapshot> slides)
    {
        ArgumentNullException.ThrowIfNull(slides);
        Id = id;
        Revision = revision;
        Slides = Array.AsReadOnly(slides.ToArray());
    }

    public Guid Id { get; }
    public int Revision { get; }
    public IReadOnlyList<SlideSnapshot> Slides { get; }
}
