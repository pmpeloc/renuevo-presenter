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
}
