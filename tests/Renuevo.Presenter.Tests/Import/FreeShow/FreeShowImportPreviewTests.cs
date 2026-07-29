using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Import.FreeShow;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Import.FreeShow;

public sealed class FreeShowImportPreviewTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly SongLibrary _library;

    public FreeShowImportPreviewTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");
        _database = new LibraryDatabase(_path);
        _library = new SongLibrary(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    private static SongDraft Draft(string title, string? ccli = null) => new(
        title,
        Author: null,
        Composer: null,
        Publisher: null,
        Copyright: null,
        Ccli: ccli,
        Year: null,
        Key: null,
        Category: null,
        Sections: [],
        Sequence: []);

    [Fact]
    public void NewSongWithNoExistingMatchIsNew()
    {
        var results = FreeShowImportPreview.Evaluate(_library, [Draft("Canción totalmente nueva", "999")]);

        Assert.IsType<NewSong>(Assert.Single(results));
    }

    [Fact]
    public void SameCcliAsExistingSongIsPossibleDuplicate()
    {
        var existing = _library.Create(Draft("Título viejo", "12345"));
        var incoming = Draft("Título totalmente distinto", "12345");

        var results = FreeShowImportPreview.Evaluate(_library, [incoming]);

        var duplicate = Assert.IsType<PossibleDuplicateSong>(Assert.Single(results));
        Assert.Equal(existing.Id, duplicate.Existing.Id);
    }

    [Fact]
    public void NormalizedTitleMatchWithoutCcliIsPossibleDuplicate()
    {
        var existing = _library.Create(Draft("Cuán Grande Es Él"));
        var incoming = Draft("  cuan   GRANDE es el  ");

        var results = FreeShowImportPreview.Evaluate(_library, [incoming]);

        var duplicate = Assert.IsType<PossibleDuplicateSong>(Assert.Single(results));
        Assert.Equal(existing.Id, duplicate.Existing.Id);
    }

    [Fact]
    public void DifferentSongWithNoCcliOrTitleOverlapIsNew()
    {
        _library.Create(Draft("Canción A", "111"));
        _library.Create(Draft("Canción B", "222"));

        var incoming = Draft("Una canción completamente distinta", "333");

        var results = FreeShowImportPreview.Evaluate(_library, [incoming]);

        Assert.IsType<NewSong>(Assert.Single(results));
    }
}
