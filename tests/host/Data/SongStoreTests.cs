using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Tests.Data;

public class SongStoreTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "renuevo-tests", $"{Guid.NewGuid():N}.db");
    private readonly Database _db;

    public SongStoreTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        _db = new Database(_dbPath);
    }

    public void Dispose()
    {
        _db.Dispose();
        File.Delete(_dbPath);
    }

    private SongStore Store => new(_db);

    [Fact]
    public void Create_AssignsIdAndPersists()
    {
        var song = Store.Create("Sublime gracia", "Sublime gracia del Señor\n\nFui ciego mas hoy veo yo");

        Assert.False(string.IsNullOrEmpty(song.Id));
        var loaded = Store.Get(song.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Sublime gracia", loaded.Title);
        Assert.Contains("Fui ciego", loaded.Lyrics);
    }

    [Fact]
    public void Search_MatchesTitle_IgnoringCaseAndAccents()
    {
        Store.Create("Sublime gracia", "letra uno");
        Store.Create("Otra canción", "letra dos");

        var results = Store.List("SUBLIMÉ");

        Assert.Equal("Sublime gracia", Assert.Single(results).Title);
    }

    [Fact]
    public void Search_IgnoresFormatMarks_EvenInTheMiddleOfAWord()
    {
        Store.Create("Con formato", "San[b]to[/b] es el [color=#FFD400]Señor[/color] [size=150]fuerte[/size]");
        Store.Create("Con acordes", "[B] gloria [Am] a Dios");

        Assert.Equal("Con formato", Assert.Single(Store.List("santo es el señor fuerte")).Title);
        // lo que no es una marca de formato (acordes) se sigue buscando tal cual
        Assert.Equal("Con acordes", Assert.Single(Store.List("[b] gloria")).Title);
    }

    [Fact]
    public void Search_MatchesLyrics()
    {
        Store.Create("Canción A", "en las aguas profundas");
        Store.Create("Canción B", "otra letra");

        var results = Store.List("aguas");

        Assert.Equal("Canción A", Assert.Single(results).Title);
    }

    [Fact]
    public void Search_TitleMatchesRankBeforeLyricsMatches()
    {
        Store.Create("Canción del mar", "sin la palabra");
        Store.Create("Otra", "el mar profundo");

        var results = Store.List("mar");

        Assert.Equal(2, results.Count);
        Assert.Equal("Canción del mar", results[0].Title);
    }

    [Fact]
    public void List_WithoutQuery_ReturnsAllOrderedByTitle()
    {
        Store.Create("Zapato", "x");
        Store.Create("Alfa", "y");

        var results = Store.List(null);

        Assert.Equal(["Alfa", "Zapato"], results.Select(s => s.Title).ToArray());
    }

    [Fact]
    public void Update_ChangesContentAndBumpsUpdatedAt()
    {
        var song = Store.Create("Título", "letra");
        var before = Store.Get(song.Id)!.UpdatedAt;

        Store.Update(song.Id, "Título nuevo", "letra nueva");

        var updated = Store.Get(song.Id)!;
        Assert.Equal("Título nuevo", updated.Title);
        Assert.Equal("letra nueva", updated.Lyrics);
        Assert.True(string.CompareOrdinal(updated.UpdatedAt, before) >= 0);
    }

    [Fact]
    public void Delete_IsSoft_AndHidesFromListAndGet()
    {
        var song = Store.Create("Borrable", "x");
        Store.Delete(song.Id);

        Assert.Empty(Store.List(null));
        Assert.Null(Store.Get(song.Id));
    }

    [Fact]
    public void Changed_FiresOnCreateUpdateDelete()
    {
        var ids = new List<string>();
        var store = Store;
        store.Changed += ids.Add;

        var song = store.Create("a", "b");
        store.Update(song.Id, "a2", "b2");
        store.Delete(song.Id);

        Assert.Equal([song.Id, song.Id, song.Id], ids);
    }
}
