using Renuevo.Presenter.Library;
using Renuevo.Presenter.Presentation;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

public sealed class PresentationSnapshotBuilderTests
{
    private static SongRecord Song(IReadOnlyList<SongSection> sections, IReadOnlyList<string> sequence, int revision = 1) => new(
        Guid.NewGuid(),
        "Título de prueba",
        Author: null,
        Composer: null,
        Publisher: null,
        Copyright: null,
        Ccli: null,
        Year: null,
        Key: null,
        Category: null,
        Sections: sections,
        Sequence: sequence,
        Revision: revision,
        UpdatedAt: DateTimeOffset.UtcNow,
        DeletedAt: null);

    [Fact]
    public void FromSongRepeatsSlidesOfARepeatedSectionInSequenceOrder()
    {
        var song = Song(
            sections:
            [
                new SongSection("v1", "Verso 1", [new SlideSnapshot("v1-1", "Verso uno")]),
                new SongSection("c", "Coro", [new SlideSnapshot("c-1", "Coro texto")])
            ],
            sequence: ["v1", "c", "v1", "c"],
            revision: 3);

        var snapshot = PresentationSnapshotBuilder.FromSong(song);

        Assert.Equal(song.Id, snapshot.Id);
        Assert.Equal(3, snapshot.Revision);
        Assert.Equal(
            new[] { "Verso uno", "Coro texto", "Verso uno", "Coro texto" },
            snapshot.Slides.Select(s => s.Text).ToArray());
    }

    [Fact]
    public void FromVerseWithShortTextProducesOneSlide()
    {
        var verse = new BibleVerseRecord(
            Guid.NewGuid(),
            "Juan",
            42,
            3,
            16,
            "Porque de tal manera amó Dios al mundo, que ha dado a su Hijo unigénito.");

        var snapshot = PresentationSnapshotBuilder.FromVerse(verse);

        Assert.Single(snapshot.Slides);
        Assert.Equal("Juan 3:16", snapshot.Slides[0].Id);
        Assert.Equal(verse.Text, snapshot.Slides[0].Text);
    }

    [Fact]
    public void FromVerseWithLongTextSplitsAtPunctuationNearestCenter()
    {
        const string longText =
            "En aquellos dias el rey convoco a todo el pueblo desde el mayor hasta el menor y les hablo " +
            "con gran solemnidad acerca de las leyes que debian guardar en todas las ciudades del reino " +
            "durante siete dias completos sin interrupcion alguna. Y despues de esto el pueblo se reunio " +
            "de nuevo en la plaza principal para escuchar la lectura completa del libro y todos juntos " +
            "alzaron su voz y adoraron postrados con el rostro en tierra dando gracias por la misericordia recibida";

        var periodIndex = longText.IndexOf('.');
        var expectedFirst = longText[..(periodIndex + 1)];
        var expectedSecond = longText[(periodIndex + 1)..].TrimStart();

        var verse = new BibleVerseRecord(Guid.NewGuid(), "Ester", 16, 8, 9, longText);

        var snapshot = PresentationSnapshotBuilder.FromVerse(verse);

        Assert.Equal(2, snapshot.Slides.Count);
        Assert.Equal("Ester 8:9 (1/2)", snapshot.Slides[0].Id);
        Assert.Equal("Ester 8:9 (2/2)", snapshot.Slides[1].Id);
        Assert.Equal(expectedFirst, snapshot.Slides[0].Text);
        Assert.Equal(expectedSecond, snapshot.Slides[1].Text);
    }

    [Fact]
    public void FromSongIntegratesWithRealPresentationSessionWithoutBreakingContract()
    {
        var song = Song(
            sections: [new SongSection("v1", "Verso 1", [new SlideSnapshot("v1-1", "Actual"), new SlideSnapshot("v1-2", "Siguiente")])],
            sequence: ["v1"]);

        var session = new PresentationSession();

        session.Load(PresentationSnapshotBuilder.FromSong(song));

        Assert.Equal("Actual", session.Current?.Text);
        Assert.Equal("Siguiente", session.Next?.Text);
    }

    [Fact]
    public void BuildSlideGridGroupsSlidesBySectionWithAbsoluteIndex()
    {
        var song = Song(
            sections:
            [
                new SongSection("v1", "Verso 1", [new SlideSnapshot("v1-1", "Verso uno")]),
                new SongSection("c", "Coro", [new SlideSnapshot("c-1", "Coro texto")])
            ],
            sequence: ["v1", "c", "v1", "c"]);

        var flat = PresentationSnapshotBuilder.FromSong(song);
        var grid = PresentationSnapshotBuilder.BuildSlideGrid(song);

        Assert.Equal(2, grid.Count);

        Assert.Equal("v1", grid[0].Key);
        Assert.Equal("Verso 1", grid[0].Label);
        Assert.Equal(2, grid[0].Cards.Count);
        Assert.Equal(0, grid[0].Cards[0].AbsoluteIndex);
        Assert.Equal(2, grid[0].Cards[1].AbsoluteIndex);
        Assert.Equal(flat.Slides[0].Text, grid[0].Cards[0].Slide.Text);
        Assert.Equal(flat.Slides[2].Text, grid[0].Cards[1].Slide.Text);

        Assert.Equal("c", grid[1].Key);
        Assert.Equal("Coro", grid[1].Label);
        Assert.Equal(2, grid[1].Cards.Count);
        Assert.Equal(1, grid[1].Cards[0].AbsoluteIndex);
        Assert.Equal(3, grid[1].Cards[1].AbsoluteIndex);
        Assert.Equal(flat.Slides[1].Text, grid[1].Cards[0].Slide.Text);
        Assert.Equal(flat.Slides[3].Text, grid[1].Cards[1].Slide.Text);
    }

    [Fact]
    public void BuildSlideGridForVerseReturnsSingleUnlabeledSection()
    {
        var verse = new BibleVerseRecord(
            Guid.NewGuid(),
            "Juan",
            42,
            3,
            16,
            "Porque de tal manera amó Dios al mundo, que ha dado a su Hijo unigénito.");

        var flat = PresentationSnapshotBuilder.FromVerse(verse);
        var grid = PresentationSnapshotBuilder.BuildSlideGrid(verse);

        Assert.Single(grid);
        Assert.Null(grid[0].Key);
        Assert.Null(grid[0].Label);
        Assert.Equal(flat.Slides.Count, grid[0].Cards.Count);

        for (var i = 0; i < flat.Slides.Count; i++)
        {
            Assert.Equal(i, grid[0].Cards[i].AbsoluteIndex);
            Assert.Equal(flat.Slides[i].Text, grid[0].Cards[i].Slide.Text);
        }
    }
}
