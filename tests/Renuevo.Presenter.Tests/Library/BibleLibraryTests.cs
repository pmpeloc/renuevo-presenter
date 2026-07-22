using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Import.Bibles;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

public sealed class BibleLibraryTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly BibleLibrary _library;

    public BibleLibraryTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");
        _database = new LibraryDatabase(_path);
        _library = new BibleLibrary(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    private long CountRows(string table)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table};";
        return (long)command.ExecuteScalar()!;
    }

    [Fact]
    public void ImportPersistsVersionAndAllVersesInOneTransaction()
    {
        using var stream = File.OpenRead(FixturePath("valid-bible.xml"));
        var (name, abbreviation, verses) = BibleXmlParser.Parse(stream);

        var version = _library.Import(name, abbreviation, verses);

        Assert.Equal(1L, CountRows("bible_versions"));
        Assert.Equal(2L, CountRows("bible_verses"));

        using var command = _database.Connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM bible_verses WHERE version_id = $id;";
        command.Parameters.AddWithValue("$id", version.Id.ToString());
        Assert.Equal(2L, (long)command.ExecuteScalar()!);
    }

    [Fact]
    public void ImportRollsBackCompletelyWhenAVerseIsInvalidMidBatch()
    {
        // Fila inválida a mitad de lote: dos versículos con la misma clave primaria
        // (version_id, book, chapter, verse) — la segunda inserción viola la restricción
        // y debe revertir también la primera y la versión ya insertadas en la misma transacción.
        var verses = new List<BibleVerseDraft>
        {
            new("Génesis", 0, 1, 1, "Primer versículo, válido."),
            new("Génesis", 0, 1, 1, "Versículo duplicado que rompe la clave primaria."),
        };

        Assert.Throws<SqliteException>(() => _library.Import("Versión de prueba", "VP", verses));

        Assert.Equal(0L, CountRows("bible_versions"));
        Assert.Equal(0L, CountRows("bible_verses"));
    }

    [Fact]
    public void ListVersionsReturnsImportedVersions()
    {
        var imported = _library.Import(
            "Versión de prueba",
            "VP",
            [new BibleVerseDraft("Juan", 0, 1, 1, "En el principio.")]);

        var versions = _library.ListVersions();

        Assert.Contains(imported, versions);
    }

    [Fact]
    public void ListBooksPreservesImportedBookOrder()
    {
        var version = _library.Import(
            "Versión de prueba",
            "VP",
            [
                new BibleVerseDraft("Juan", 1, 1, 1, "En el principio."),
                new BibleVerseDraft("Génesis", 0, 1, 1, "En el principio creó Dios."),
                new BibleVerseDraft("Juan", 1, 2, 1, "Hubo una boda.")
            ]);

        var books = _library.ListBooks(version.Id);

        Assert.Equal(new[] { "Génesis", "Juan" }, books);
    }

    [Fact]
    public void FindVersesReturnsRequestedChapterInVerseOrder()
    {
        var version = _library.Import(
            "Versión de prueba",
            "VP",
            [
                new BibleVerseDraft("Juan", 0, 3, 2, "Este vino a Jesús de noche."),
                new BibleVerseDraft("Juan", 0, 4, 1, "Cuando Jesús supo."),
                new BibleVerseDraft("Juan", 0, 3, 1, "Había un hombre de los fariseos.")
            ]);

        var verses = _library.FindVerses(version.Id, "Juan", 3);

        Assert.Equal(new[] { 1, 2 }, verses.Select(verse => verse.Verse));
        Assert.All(verses, verse =>
        {
            Assert.Equal(version.Id, verse.VersionId);
            Assert.Equal("Juan", verse.Book);
            Assert.Equal(3, verse.Chapter);
        });
    }
}
