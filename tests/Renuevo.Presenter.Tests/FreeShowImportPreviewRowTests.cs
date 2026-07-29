using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Import.FreeShow;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests;

public sealed class FreeShowImportPreviewRowTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly SongLibrary _library;

    public FreeShowImportPreviewRowTests()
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
    public void BuildRowsMarksNewDraftsSelectedAndDuplicatesUnselected()
    {
        var existing = _library.Create(Draft("Título viejo", "12345"));
        var newDraft = Draft("Canción totalmente nueva", "999");
        var duplicateDraft = Draft("Título distinto", "12345");

        var evaluated = FreeShowImportPreview.Evaluate(_library, [newDraft, duplicateDraft]);
        var rows = FreeShowFileImport.BuildRows(evaluated);

        Assert.Equal(2, rows.Count);

        var newRow = rows[0];
        Assert.True(newRow.IsSelected);
        Assert.False(newRow.IsDuplicate);
        Assert.Null(newRow.DuplicateOfTitle);

        var duplicateRow = rows[1];
        Assert.False(duplicateRow.IsSelected);
        Assert.True(duplicateRow.IsDuplicate);
        Assert.Equal(existing.Title, duplicateRow.DuplicateOfTitle);
    }
}
