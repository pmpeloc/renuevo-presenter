using Renuevo.Presenter.Presentation;
using Xunit;

namespace Renuevo.Presenter.Tests.Presentation;

public sealed class PresentationSessionTests
{
    private static PresentationItemSnapshot Item(int revision = 1) => new(
        Guid.Parse("b113dd18-0500-4699-b4fd-d0a9c774d45e"),
        revision,
        [new("1", "Actual"), new("2", "Siguiente")]);

    [Fact]
    public void LoadPublishesFirstAndSecondSlides()
    {
        var session = new PresentationSession();

        session.Load(Item());

        Assert.Equal("Actual", session.Current?.Text);
        Assert.Equal("Siguiente", session.Next?.Text);
    }

    [Fact]
    public void LastSlideHasNoNextSlide()
    {
        var session = new PresentationSession();
        session.Load(Item());

        Assert.True(session.MoveNext());

        Assert.Equal("Siguiente", session.Current?.Text);
        Assert.Null(session.Next);
        Assert.False(session.MoveNext());
    }

    [Fact]
    public void BlackoutChangesOnlyPublicVisibilityState()
    {
        var session = new PresentationSession();
        session.Load(Item());

        session.SetPublicBlackout(true);

        Assert.True(session.IsPublicBlackout);
        Assert.Equal("Actual", session.Current?.Text);
    }

    [Fact]
    public void ReloadReplacesSnapshotRevision()
    {
        var session = new PresentationSession();
        session.Load(Item());

        session.Load(Item(revision: 2));

        Assert.Equal(2, session.ActiveItem?.Revision);
    }
}
