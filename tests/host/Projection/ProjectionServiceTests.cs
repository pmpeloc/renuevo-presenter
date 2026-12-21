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

    // Dos cambios a la vez (el operador y el celular, o dos pedidos seguidos): los avisos salían
    // fuera del candado y podían llegar al revés, dejando a todas las pantallas con el estado
    // viejo hasta el próximo cambio. El último aviso tiene que ser siempre el estado que quedó.
    [Fact]
    public void ConcurrentMutations_AreAnnouncedInOrder_SoTheLastEventIsTheFinalState()
    {
        for (var round = 0; round < 300; round++)
        {
            var service = new ProjectionService();
            ProjectionState? last = null;
            service.Changed += state =>
            {
                if (!state.Clear)
                {
                    Thread.Sleep(1); // el aviso del primer cambio se demora: el del segundo lo pasa
                }
                last = state;
            };

            Parallel.Invoke(() => service.SetBlack(true), () => service.SetClear(true));

            Assert.Equal(service.State, last);
        }
    }

    [Fact]
    public void SetDisplay_KeepsVideoPausedAndOnlyKnownVideoRates()
    {
        var service = new ProjectionService();

        service.SetDisplay(service.State.Display with { VideoPaused = true, VideoRate = 0.75 });
        Assert.True(service.State.Display.VideoPaused);
        Assert.Equal(0.75, service.State.Display.VideoRate);

        service.SetDisplay(service.State.Display with { VideoRate = 0.5 });
        Assert.Equal(0.5, service.State.Display.VideoRate);

        service.SetDisplay(service.State.Display with { VideoRate = 3 });
        Assert.Equal(1, service.State.Display.VideoRate);
        service.SetDisplay(service.State.Display with { VideoRate = double.NaN });
        Assert.Equal(1, service.State.Display.VideoRate);
    }

    [Fact]
    public void SetBackground_ANewBackgroundStartsPlaying_ButTheSameOneKeepsThePause()
    {
        var service = new ProjectionService();
        service.SetBackground("/media/a.mp4", "video");
        service.SetDisplay(service.State.Display with { VideoPaused = true });

        service.SetBackground("/media/a.mp4", "video");
        Assert.True(service.State.Display.VideoPaused);

        service.SetBackground("/media/b.mp4", "video");
        Assert.True(service.State.Display.VideoPaused != true);
    }

    [Fact]
    public void SetDisplay_KeepsBoxColorAndKnownTransitions_AndDropsAnythingElse()
    {
        var service = new ProjectionService();

        service.SetDisplay(service.State.Display with { BoxColor = "#0B2A5B", TextTransition = "blur", MediaTransition = "fade", VideoLoop = false, VideoMuted = true });
        Assert.Equal("#0B2A5B", service.State.Display.BoxColor);
        Assert.Equal("blur", service.State.Display.TextTransition);
        Assert.Equal("fade", service.State.Display.MediaTransition);
        Assert.False(service.State.Display.VideoLoop);
        Assert.True(service.State.Display.VideoMuted);

        // "blur" es solo para la letra; lo desconocido (de la nube o de otra versión) es "sin transición"
        service.SetDisplay(service.State.Display with { BoxColor = "url(x)", TextTransition = "spin", MediaTransition = "blur" });
        Assert.Null(service.State.Display.BoxColor);
        Assert.Null(service.State.Display.TextTransition);
        Assert.Null(service.State.Display.MediaTransition);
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

        service.SetLive(new LiveItem("Sublime gracia", "song", [new SlideData("uno"), new SlideData("DOS corregido"), new SlideData("tres")]), refresh: true);

        Assert.Equal("DOS corregido", service.State.CurrentText);
        Assert.True(service.State.Clear);
    }

    private static LiveItem SongOf(string id, params string[] slides) =>
        new("Canción", "song", slides.Select(s => new SlideData(s)).ToList(), id);

    [Theory]
    // el slide actual sigue existiendo: va a su nueva posición
    [InlineData("a|b|c", 1, "x|a|b|c", 2)]
    // el slide actual fue eliminado: cae al anterior que sobreviva
    [InlineData("a|b|c", 1, "a|c", 0)]
    // nada sobrevive y cambió la cantidad: al principio
    [InlineData("a|b", 1, "x|y|z", 0)]
    // se corrigió justo el slide que está en pantalla: se queda donde está
    [InlineData("a|b|c", 1, "a|b corregida|c", 1)]
    // se le dio formato a toda la canción: se queda donde está
    [InlineData("a|b|c", 2, "[b]a[/b]|[b]b[/b]|[b]c[/b]", 2)]
    // Reporte del dueño ("salta a cualquier letra"): en el SEGUNDO estribillo, corregir otra
    // estrofa mandaba la proyección al primer estribillo (se buscaba el texto desde el principio)
    [InlineData("v1|coro|v2|coro|v3", 3, "v1 corregido|coro|v2|coro|v3", 3)]
    [InlineData("v1|coro|v2|coro|v3", 3, "intro|v1|coro|v2|coro|v3", 4)]
    [InlineData("v1|coro|v2|coro|v3", 1, "v1|coro|v2|coro corregido|v3", 1)]
    // se borró el segundo estribillo estando en él: queda en el estribillo que sigue existiendo
    [InlineData("v1|coro|v2|coro|v3", 3, "v1|coro|v2|v3", 1)]
    public void Refresh_KeepsTheProjectionOnTheSameSlide(string before, int index, string after, int expected)
    {
        var service = new ProjectionService();
        service.SetLive(SongOf("s1", before.Split('|')), index);

        service.SetLive(SongOf("s1", after.Split('|')), refresh: true);

        Assert.Equal(expected, service.State.SlideIndex);
        Assert.Equal(after.Split('|')[expected], service.State.CurrentText);
    }

    [Fact]
    public void Refresh_UsesWhereTheProjectionIsNow_NotWhereItWasWhenTheEditStarted()
    {
        // el operador siguió pasando diapositivas mientras se guardaba la edición: el
        // refresco no lo devuelve a la diapositiva vieja
        var service = new ProjectionService();
        service.SetLive(SongOf("s1", "a", "b", "c", "d"));
        service.Next();
        service.Next();

        service.SetLive(SongOf("s1", "a corregida", "b", "c", "d"), index: 0, refresh: true);

        Assert.Equal(2, service.State.SlideIndex);
        Assert.Equal("c", service.State.CurrentText);
    }

    [Fact]
    public void Refresh_OfSomethingThatIsNoLongerLive_ChangesNothing()
    {
        // se editó la canción en vivo y enseguida se proyectó un versículo: el refresco de la
        // canción, que llega después, no le saca la pantalla al versículo
        var service = new ProjectionService();
        service.SetLive(SongOf("s1", "a", "b"));
        service.SetLive(new LiveItem("Juan 3", "bible", [new SlideData("Porque de tal manera", "Juan 3:16")], "bible:x"));

        service.SetLive(SongOf("s1", "a corregida", "b"), refresh: true);

        Assert.Equal("bible:x", service.State.ItemId);
        Assert.Equal("Porque de tal manera", service.State.CurrentText);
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

    [Theory]
    [InlineData("pptx")]
    [InlineData("html")]
    public void ChoosingABackground_WhileAPresentationIsLive_ShowsTheBackground(string kind)
    {
        // Pedido del dueño (2026-12-17): tocar un video con un PowerPoint en vivo no cambiaba
        // nada; había que poner una letra o un versículo para sacar la presentación.
        var service = new ProjectionService();
        service.SetLive(new LiveItem("Anuncios", kind, [new SlideData("", null, "/pptx/h/1.png")]));

        service.SetBackground("/media/x.mp4", "video");

        Assert.True(service.State.Clear);
        Assert.Equal("/media/x.mp4", service.State.BackgroundUrl);
    }

    [Fact]
    public void ChoosingABackground_UnderASong_KeepsTheLyrics()
    {
        var service = new ProjectionService();
        service.SetLive(new LiveItem("Canción", "song", [new SlideData("letra")]));

        service.SetBackground("/media/x.mp4", "video");
        Assert.False(service.State.Clear);

        // y quitar el fondo con una presentación en vivo no la tapa
        service.SetLive(new LiveItem("Anuncios", "pptx", [new SlideData("", null, "/pptx/h/1.png")]));
        service.SetBackground(null, null);
        Assert.False(service.State.Clear);
    }

    [Fact]
    public void PptxLive_KeepsTheBackground_ItOnlyCoversIt()
    {
        // Pedido del dueño (2026-11-17): la presentación tapa el fondo pero no lo quita; al
        // "Limpiar" la presentación tiene que volver a verse el video que estaba.
        var service = new ProjectionService();
        service.SetBackground("/media/x.mp4", "video");
        service.SetLive(new LiveItem("Anuncios", "pptx", [new SlideData("", null, "/pptx/h/1.png")]));

        Assert.Equal("/media/x.mp4", service.State.BackgroundUrl);
        Assert.Equal("video", service.State.BackgroundKind);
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
        service.ToggleBackground();
        Assert.Null(service.State.BackgroundUrl);
        service.ToggleBackground();
        Assert.Equal("/media/y.webp", service.State.BackgroundUrl);
    }

    [Fact]
    public void HtmlDeckLive_KeepsTheBackground_AndExposesUrl()
    {
        var service = new ProjectionService();
        service.SetBackground("/media/x.mp4", "video");
        service.SetLive(new LiveItem("Solas", "html", [new SlideData("apunte 1"), new SlideData("apunte 2")],
            "deck:abc", "/decks/abc/index.html"), 1);

        Assert.Equal("/media/x.mp4", service.State.BackgroundUrl);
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
