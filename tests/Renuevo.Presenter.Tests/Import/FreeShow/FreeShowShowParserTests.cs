using Renuevo.Presenter.Import.FreeShow;
using Xunit;

namespace Renuevo.Presenter.Tests.Import.FreeShow;

public sealed class FreeShowShowParserTests
{
    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    [Fact]
    public void ParsesRealShowFixtureIntoSongDraft()
    {
        var json = File.ReadAllText(FixturePath("sample.show"));

        var draft = FreeShowShowParser.Parse(json);

        Assert.Equal("Cuán Grande Es Él", draft.Title);
        Assert.Equal("Stuart K. Hine", draft.Author);
        Assert.Null(draft.Composer);
        Assert.Equal("Manna Music", draft.Publisher);
        Assert.Equal("1949, 1953", draft.Copyright);
        Assert.Equal("14181", draft.Ccli);
        Assert.Equal(1949, draft.Year);
        Assert.Equal("G", draft.Key);

        Assert.Equal(3, draft.Sections.Count);

        Assert.Equal("slideVerse1", draft.Sections[0].Key);
        Assert.Equal("Verso 1", draft.Sections[0].Label);
        Assert.Equal(
            "Señor mi Dios, al contemplar los cielos\nEl firmamento y las estrellas mil",
            draft.Sections[0].Slides[0].Text);

        Assert.Equal("slideChorus", draft.Sections[1].Key);
        Assert.Equal("Coro", draft.Sections[1].Label);
        Assert.Equal(
            "Mi corazón entona la canción:\nCuán grande es Él, cuán grande es Él",
            draft.Sections[1].Slides[0].Text);

        Assert.Equal("slideVerse2", draft.Sections[2].Key);
        Assert.Equal("Verso 2", draft.Sections[2].Label);

        // Orden preservado según layouts[activeLayout].slides, incluida la repetición del coro.
        Assert.Equal(
            new[] { "slideVerse1", "slideChorus", "slideVerse2", "slideChorus" },
            draft.Sequence);
    }
}
