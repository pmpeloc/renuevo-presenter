using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Import.Bibles;

namespace Renuevo.Presenter.Library;

public sealed class BibleLibrary
{
    private readonly LibraryDatabase _database;

    public BibleLibrary(LibraryDatabase database)
    {
        _database = database;
    }

    public BibleVersionRecord Import(string versionName, string versionAbbreviation, IReadOnlyList<BibleVerseDraft> verses)
    {
        var id = Guid.NewGuid();

        using var transaction = _database.Connection.BeginTransaction();

        using (var insertVersion = _database.Connection.CreateCommand())
        {
            insertVersion.Transaction = transaction;
            insertVersion.CommandText = "INSERT INTO bible_versions (id, name, abbreviation) VALUES ($id, $name, $abbreviation);";
            insertVersion.Parameters.AddWithValue("$id", id.ToString());
            insertVersion.Parameters.AddWithValue("$name", versionName);
            insertVersion.Parameters.AddWithValue("$abbreviation", versionAbbreviation);
            insertVersion.ExecuteNonQuery();
        }

        using (var insertVerse = _database.Connection.CreateCommand())
        {
            insertVerse.Transaction = transaction;
            insertVerse.CommandText = """
                INSERT INTO bible_verses (version_id, book, book_order, chapter, verse, text)
                VALUES ($versionId, $book, $bookOrder, $chapter, $verse, $text);
                """;

            var versionIdParam = insertVerse.Parameters.Add("$versionId", SqliteType.Text);
            var bookParam = insertVerse.Parameters.Add("$book", SqliteType.Text);
            var bookOrderParam = insertVerse.Parameters.Add("$bookOrder", SqliteType.Integer);
            var chapterParam = insertVerse.Parameters.Add("$chapter", SqliteType.Integer);
            var verseParam = insertVerse.Parameters.Add("$verse", SqliteType.Integer);
            var textParam = insertVerse.Parameters.Add("$text", SqliteType.Text);

            versionIdParam.Value = id.ToString();

            foreach (var verse in verses)
            {
                bookParam.Value = verse.Book;
                bookOrderParam.Value = verse.BookOrder;
                chapterParam.Value = verse.Chapter;
                verseParam.Value = verse.Verse;
                textParam.Value = verse.Text;
                insertVerse.ExecuteNonQuery();
            }
        }

        transaction.Commit();

        return new BibleVersionRecord(id, versionName, versionAbbreviation);
    }
}
