using Renuevo.Presenter.Presentation;
using Xunit;

namespace Renuevo.Presenter.Tests.Presentation;

public sealed class PresentationSessionTests
{
    private static PresentationItemSnapshot Item(int revision = 1) => new(
        Guid.Parse("b113dd18-0500-4699-b4fd-d0a9c774d45e"),
        revision,
        [new("1", "Actual"), new("2", "Siguiente")]);

    private static PresentationItemSnapshot ItemWithSlides(params string[] texts) => new(
        Guid.Parse("b113dd18-0500-4699-b4fd-d0a9c774d45e"),
        1,
        [.. texts.Select((text, index) => new SlideSnapshot((index + 1).ToString(), text))]);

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

    [Fact]
    public void LoadingTakesAnImmutableCopyOfSlides()
    {
        List<SlideSnapshot> slides = [new("1", "Actual"), new("2", "Siguiente")];
        var item = new PresentationItemSnapshot(Guid.NewGuid(), 1, slides);
        var session = new PresentationSession();
        session.Load(item);

        slides[0] = new SlideSnapshot("1", "Cambiada");
        slides[1] = new SlideSnapshot("2", "También cambiada");

        Assert.Equal("Actual", session.Current?.Text);
        Assert.Equal("Siguiente", session.Next?.Text);
    }

    [Fact]
    public void SnapshotSlidesCannotBeMutatedThroughACollectionCast()
    {
        List<SlideSnapshot> source = [new("1", "Actual")];
        var item = new PresentationItemSnapshot(Guid.NewGuid(), 1, source);

        var slides = Assert.IsAssignableFrom<IList<SlideSnapshot>>(item.Slides);

        Assert.Throws<NotSupportedException>(() => slides[0] = new SlideSnapshot("1", "Cambiada"));
    }

    [Fact]
    public void LoadNotifiesActiveAndVisibleSlides()
    {
        var session = new PresentationSession();
        List<string?> changes = [];
        session.PropertyChanged += (_, eventArgs) => changes.Add(eventArgs.PropertyName);

        session.Load(Item());

        Assert.Equal(
            [nameof(PresentationSession.ActiveItem), nameof(PresentationSession.Current), nameof(PresentationSession.Next)],
            changes);
    }

    [Fact]
    public void MovingNextNotifiesVisibleSlides()
    {
        var session = new PresentationSession();
        session.Load(Item());
        List<string?> changes = [];
        session.PropertyChanged += (_, eventArgs) => changes.Add(eventArgs.PropertyName);

        session.MoveNext();

        Assert.Equal([nameof(PresentationSession.Current), nameof(PresentationSession.Next)], changes);
    }

    [Fact]
    public void MovingPreviousNotifiesVisibleSlides()
    {
        var session = new PresentationSession();
        session.Load(Item());
        session.MoveNext();
        List<string?> changes = [];
        session.PropertyChanged += (_, eventArgs) => changes.Add(eventArgs.PropertyName);

        session.MovePrevious();

        Assert.Equal([nameof(PresentationSession.Current), nameof(PresentationSession.Next)], changes);
    }

    [Fact]
    public void MoveToJumpsDirectlyToGivenIndexAndNotifiesCurrentAndNext()
    {
        var session = new PresentationSession();
        session.Load(ItemWithSlides("Uno", "Dos", "Tres", "Cuatro"));
        List<string?> changes = [];
        session.PropertyChanged += (_, eventArgs) => changes.Add(eventArgs.PropertyName);

        Assert.True(session.MoveTo(3));

        Assert.Equal("Cuatro", session.Current?.Text);
        Assert.Null(session.Next);
        Assert.Equal([nameof(PresentationSession.Current), nameof(PresentationSession.Next)], changes);
    }

    [Fact]
    public void CurrentIndexTracksSlideIndexAcrossLoadAndNavigation()
    {
        var session = new PresentationSession();

        session.Load(ItemWithSlides("Uno", "Dos", "Tres", "Cuatro"));
        Assert.Equal(0, session.CurrentIndex);

        session.MoveNext();
        Assert.Equal(1, session.CurrentIndex);

        session.MoveTo(3);
        Assert.Equal(3, session.CurrentIndex);

        session.Load(new PresentationItemSnapshot(Guid.NewGuid(), 1, []));
        Assert.Equal(-1, session.CurrentIndex);
    }

    [Fact]
    public void MoveToIgnoresOutOfRangeIndex()
    {
        var session = new PresentationSession();
        session.Load(ItemWithSlides("Uno", "Dos", "Tres", "Cuatro"));

        Assert.False(session.MoveTo(-1));
        Assert.Equal("Uno", session.Current?.Text);

        Assert.False(session.MoveTo(4));
        Assert.Equal("Uno", session.Current?.Text);
    }

    [Fact]
    public void SetPublicTextClearedTogglesIndependentlyFromBackgroundAndBlackout()
    {
        var session = new PresentationSession();
        session.Load(Item());
        List<string?> textChanges = [];
        session.PropertyChanged += (_, eventArgs) => textChanges.Add(eventArgs.PropertyName);

        session.SetPublicTextCleared(true);

        Assert.True(session.IsPublicTextCleared);
        Assert.False(session.IsPublicBackgroundCleared);
        Assert.False(session.IsPublicBlackout);
        Assert.Equal([nameof(PresentationSession.IsPublicTextCleared)], textChanges);

        List<string?> backgroundChanges = [];
        session.PropertyChanged += (_, eventArgs) => backgroundChanges.Add(eventArgs.PropertyName);

        session.SetPublicBackgroundCleared(true);

        Assert.True(session.IsPublicBackgroundCleared);
        Assert.True(session.IsPublicTextCleared);
        Assert.False(session.IsPublicBlackout);
        Assert.Equal([nameof(PresentationSession.IsPublicBackgroundCleared)], backgroundChanges);
    }

    [Fact]
    public void BlackoutNotifiesOnlyItsOwnState()
    {
        var session = new PresentationSession();
        session.Load(Item());
        List<string?> changes = [];
        session.PropertyChanged += (_, eventArgs) => changes.Add(eventArgs.PropertyName);

        session.SetPublicBlackout(true);

        Assert.Equal([nameof(PresentationSession.IsPublicBlackout)], changes);
        Assert.DoesNotContain(nameof(PresentationSession.Current), changes);
        Assert.DoesNotContain(nameof(PresentationSession.Next), changes);
    }
}
