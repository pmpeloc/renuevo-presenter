using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Library;
using Renuevo.Presenter.Presentation;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

public sealed class SongLibraryTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly SongLibrary _library;

    public SongLibraryTests()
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

    private static SongDraft SampleDraft(string title = "Grande Es Tu Fidelidad", string? category = null) => new(
        title,
        Author: "Thomas Chisholm",
        Composer: "William Runyan",
        Publisher: "Hope Publishing",
        Copyright: "1923",
        Ccli: "18723",
        Year: 1923,
        Key: "G",
        Category: category,
        Sections:
        [
            new SongSection("v1", "Verso 1", [new SlideSnapshot("v1-1", "Grande es tu fidelidad")]),
            new SongSection("c", "Coro", [new SlideSnapshot("c-1", "Oh Dios, grande es tu fidelidad")])
        ],
        Sequence: ["v1", "c", "v1", "c"]);

    [Fact]
    public void CreateAssignsIdAndFirstRevision()
    {
        var record = _library.Create(SampleDraft());

        Assert.NotEqual(Guid.Empty, record.Id);
        Assert.Equal(1, record.Revision);
    }

    [Fact]
    public void FindRoundTripsAllFields()
    {
        var draft = SampleDraft();
        var created = _library.Create(draft);

        var found = _library.Find(created.Id);

        Assert.NotNull(found);
        Assert.Equal(created.Id, found!.Id);
        Assert.Equal(draft.Title, found.Title);
        Assert.Equal(draft.Author, found.Author);
        Assert.Equal(draft.Composer, found.Composer);
        Assert.Equal(draft.Publisher, found.Publisher);
        Assert.Equal(draft.Copyright, found.Copyright);
        Assert.Equal(draft.Ccli, found.Ccli);
        Assert.Equal(draft.Year, found.Year);
        Assert.Equal(draft.Key, found.Key);
        Assert.Equal(draft.Sequence, found.Sequence);
        Assert.Equal(draft.Sections.Count, found.Sections.Count);
        for (var i = 0; i < draft.Sections.Count; i++)
        {
            Assert.Equal(draft.Sections[i].Key, found.Sections[i].Key);
            Assert.Equal(draft.Sections[i].Label, found.Sections[i].Label);
            Assert.Equal(draft.Sections[i].Slides, found.Sections[i].Slides);
        }
        Assert.Equal(created.Revision, found.Revision);
        Assert.Null(found.DeletedAt);
    }

    [Fact]
    public void SearchExcludesDeletedAndIsCaseInsensitive()
    {
        var visible = _library.Create(SampleDraft("Grande Es Tu Fidelidad"));
        var deleted = _library.Create(SampleDraft("Cuán Grande Es Él"));

        using (var markDeleted = _database.Connection.CreateCommand())
        {
            markDeleted.CommandText = "UPDATE songs SET deleted_at = $deletedAt WHERE id = $id;";
            markDeleted.Parameters.AddWithValue("$deletedAt", DateTimeOffset.UtcNow.ToString("o"));
            markDeleted.Parameters.AddWithValue("$id", deleted.Id.ToString());
            markDeleted.ExecuteNonQuery();
        }

        var lowerCaseResults = _library.Search("grande");
        var upperCaseResults = _library.Search("GRANDE");

        Assert.Contains(lowerCaseResults, s => s.Id == visible.Id);
        Assert.DoesNotContain(lowerCaseResults, s => s.Id == deleted.Id);
        Assert.Contains(upperCaseResults, s => s.Id == visible.Id);
    }

    [Fact]
    public void CreateAndFindRoundTripCategory()
    {
        var withCategory = _library.Create(SampleDraft("Con categoría", category: "Alabanzas"));
        var withoutCategory = _library.Create(SampleDraft("Sin categoría", category: null));

        Assert.Equal("Alabanzas", _library.Find(withCategory.Id)!.Category);
        Assert.Null(_library.Find(withoutCategory.Id)!.Category);
    }

    [Fact]
    public void SearchIncludesCategory()
    {
        var withCategory = _library.Create(SampleDraft("Con categoría", category: "Alabanzas"));
        var withoutCategory = _library.Create(SampleDraft("Sin categoría", category: null));

        var results = _library.Search(null);

        Assert.Equal("Alabanzas", results.Single(s => s.Id == withCategory.Id).Category);
        Assert.Null(results.Single(s => s.Id == withoutCategory.Id).Category);
    }

    [Fact]
    public void UpdateWithCorrectRevisionIncrementsAndPersists()
    {
        var created = _library.Create(SampleDraft("Título original"));
        var changed = SampleDraft("Título actualizado");

        var updated = _library.Update(created.Id, created.Revision, changed);

        Assert.Equal(created.Revision + 1, updated.Revision);
        Assert.Equal("Título actualizado", updated.Title);

        var found = _library.Find(created.Id);
        Assert.Equal("Título actualizado", found!.Title);
        Assert.Equal(created.Revision + 1, found.Revision);
    }

    [Fact]
    public void UpdateWithStaleRevisionThrowsAndWritesNothing()
    {
        var created = _library.Create(SampleDraft("Título original"));

        Assert.Throws<ConcurrencyException>(() =>
            _library.Update(created.Id, created.Revision + 1, SampleDraft("Intento con revisión vieja")));

        var found = _library.Find(created.Id);
        Assert.Equal("Título original", found!.Title);
        Assert.Equal(created.Revision, found.Revision);
    }

    [Fact]
    public void DeleteIsRecoverable()
    {
        var created = _library.Create(SampleDraft());

        _library.Delete(created.Id);

        Assert.DoesNotContain(_library.Search(null), s => s.Id == created.Id);

        var found = _library.Find(created.Id);
        Assert.NotNull(found);
        Assert.NotNull(found!.DeletedAt);
    }
}
