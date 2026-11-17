using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Tests.Projection;

public class ProjectionServiceTests
{
    private static LiveItem Song => new("Sublime gracia", "song",
    [
        new SlideData("uno"),
        new SlideData("dos"),
        new SlideData("tres"),
    ]);

    [Fact]
    public void SetDisplay_KeepsValidColors_AndDropsAnythingElse()
    {
        var service = new ProjectionService();

        service.SetDisplay(service.State.Display with { Color = "#FFD400", VerseColor = "red; background: url(x)", Italic = true });

        Assert.Equal("#FFD400", service.State.Display.Color);
        Assert.Null(service.State.Display.VerseColor); // viene del operador o de la nube: solo #RRGGBB
        Assert.True(service.State.Display.Italic);
    }

    [Fact]
    public void InitialState_HasNothingLive()
    {
        var service = new ProjectionService();
        Assert.Null(service.State.ItemTitle);
        Assert.Equal(-1, service.State.SlideIndex);
        Assert.False(service.State.Black);
        Assert.False(service.State.Clear);
    }

    [Fact]
    public void SetLive_StartsAtFirstSlide_AndResolvesTexts()
    {
        var service = new ProjectionService();
        service.SetLive(Song);

        Assert.Equal("Sublime gracia", service.State.ItemTitle);
        Assert.Equal(0, service.State.SlideIndex);
        Assert.Equal(3, service.State.SlideCount);
        Assert.Equal("uno", service.State.CurrentText);
        Assert.Equal("dos", service.State.NextText);
    }

    [Fact]
    public void Next_AdvancesAndClampsAtEnd()
    {
        var service = new ProjectionService();
        service.SetLive(Song);
        service.Next();
        service.Next();
        service.Next();

        Assert.Equal(2, service.State.SlideIndex);
        Assert.Equal("tres", service.State.CurrentText);
        Assert.Null(service.State.NextText);
    }

    [Fact]
    public void Prev_GoesBackAndClampsAtStart()
    {
        var service = new ProjectionService();
        service.SetLive(Song);
        service.Prev();

        Assert.Equal(0, service.State.SlideIndex);
    }

    [Fact]
    public void GoTo_OutOfRange_IsClamped()
    {
        var service = new ProjectionService();
        service.SetLive(Song);
        service.GoTo(99);
        Assert.Equal(2, service.State.SlideIndex);
        service.GoTo(-5);
        Assert.Equal(0, service.State.SlideIndex);
    }

    [Fact]
    public void SetLive_ClearsClearFlag_ButKeepsBlack()
    {
        var service = new ProjectionService();
        service.SetBlack(true);
        service.SetClear(true);
        service.SetLive(Song);

        Assert.True(service.State.Black);
        Assert.False(service.State.Clear);
    }

    [Fact]
    public void RefreshingTheLiveItem_AfterAnEdit_KeepsTheTextHidden()
    {
        // El operador oculta la letra (Limpiar), corrige un error y guarda: la proyección
        // toma la letra nueva pero no la destapa sola.
        var service = new ProjectionService();
        service.SetLive(Song, 1);
        service.SetClear(true);

        service.SetLive(new LiveItem("Sublime gracia", "song", [new SlideData("uno"), new SlideData("DOS corregido")]), 1, refresh: true);

        Assert.Equal("DOS corregido", service.State.CurrentText);
        Assert.True(service.State.Clear);
    }

    [Fact]
    public void BibleSlides_CarryTheirOwnReference()
    {
        var service = new ProjectionService();
        service.SetLive(new LiveItem("Juan 3", "bible",
        [
            new SlideData("texto 16", "Juan 3:16 · RVR1960"),
            new SlideData("texto 17", "Juan 3:17 · RVR1960"),
        ]));

        Assert.Equal("Juan 3:16 · RVR1960", service.State.Reference);
        service.Next();
        Assert.Equal("Juan 3:17 · RVR1960", service.State.Reference);
    }

    [Fact]
    public void PptxLive_ClearsBackgroundAutomatically()
    {
        var service = new ProjectionService();
        service.SetBackground("/media/x.mp4", "video");
        service.SetLive(new LiveItem("Anuncios", "pptx", [new SlideData("", null, "/pptx/h/1.png")]));

        Assert.Null(service.State.BackgroundUrl);
        Assert.Null(service.State.BackgroundKind);
    }

    [Fact]
    public void ToggleBackground_BringsBackTheLastOne_HoweverItWasRemoved()
    {
        var service = new ProjectionService();
        service.ToggleBackground(); // nunca hubo fondo: no pasa nada
        Assert.Null(service.State.BackgroundUrl);

        service.SetBackground("/media/x.mp4", "video");
        service.SetBackground(null, null); // botón "Quitar"
        service.ToggleBackground();
        Assert.Equal("/media/x.mp4", service.State.BackgroundUrl);
        Assert.Equal("video", service.State.BackgroundKind);

        service.ToggleBackground();
        Assert.Null(service.State.BackgroundUrl);

        service.SetBackground("/media/y.webp", "image");
        service.SetLive(new LiveItem("Anuncios", "pptx", [new SlideData("", null, "/pptx/h/1.png")])); // lo quita sola
        service.ToggleBackground();
        Assert.Equal("/media/y.webp", service.State.BackgroundUrl);
    }

    [Fact]
    public void HtmlDeckLive_ClearsBackground_AndExposesUrl()
    {
        var service = new ProjectionService();
        service.SetBackground("/media/x.mp4", "video");
        service.SetLive(new LiveItem("Solas", "html", [new SlideData("apunte 1"), new SlideData("apunte 2")],
            "deck:abc", "/decks/abc/index.html"), 1);

        Assert.Null(service.State.BackgroundUrl);
        Assert.Equal("/decks/abc/index.html", service.State.ItemUrl);
        Assert.Equal("apunte 2", service.State.CurrentText);
    }

    [Fact]
    public void Outputs_DefaultOn_AndToggle()
    {
        var service = new ProjectionService();
        Assert.True(service.State.OutputsOn);

        service.SetOutputs(false);
        Assert.False(service.State.OutputsOn);
        service.SetOutputs(true);
        Assert.True(service.State.OutputsOn);
    }

    [Fact]
    public void EveryMutation_RaisesChangedWithNewState()
    {
        var service = new ProjectionService();
        var events = new List<ProjectionState>();
        service.Changed += events.Add;

        service.SetLive(Song);
        service.Next();
        service.SetBlack(true);
        service.SetDisplay(service.State.Display with { Position = "bottom" });

        Assert.Equal(4, events.Count);
        Assert.Equal("bottom", events[^1].Display.Position);
    }
}
