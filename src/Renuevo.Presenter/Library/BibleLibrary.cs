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

        // The whole transaction (BeginTransaction through Commit) must stay under one lock span -
        // otherwise another thread could interleave a command into the same connection mid-
        // transaction.
        lock (_database.ConnectionLock)
        {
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
        }

        return new BibleVersionRecord(id, versionName, versionAbbreviation);
    }

    public IReadOnlyList<BibleVersionRecord> ListVersions()
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = "SELECT id, name, abbreviation FROM bible_versions ORDER BY name COLLATE NOCASE;";

            using var reader = command.ExecuteReader();
            var results = new List<BibleVersionRecord>();
            while (reader.Read())
            {
                results.Add(new BibleVersionRecord(
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    reader.GetString(2)));
            }

            return results;
        }
    }

    public IReadOnlyList<string> ListBooks(Guid versionId)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                SELECT book
                FROM bible_verses
                WHERE version_id = $versionId
                GROUP BY book
                ORDER BY MIN(book_order);
                """;
            command.Parameters.AddWithValue("$versionId", versionId.ToString());

            using var reader = command.ExecuteReader();
            var results = new List<string>();
            while (reader.Read())
            {
                results.Add(reader.GetString(0));
            }

            return results;
        }
    }

    public IReadOnlyList<BibleVerseRecord> FindVerses(Guid versionId, string book, int chapter)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                SELECT book_order, verse, text
                FROM bible_verses
                WHERE version_id = $versionId AND book = $book AND chapter = $chapter
                ORDER BY verse;
                """;
            command.Parameters.AddWithValue("$versionId", versionId.ToString());
            command.Parameters.AddWithValue("$book", book);
            command.Parameters.AddWithValue("$chapter", chapter);

            using var reader = command.ExecuteReader();
            var results = new List<BibleVerseRecord>();
            while (reader.Read())
            {
                results.Add(new BibleVerseRecord(
                    versionId,
                    book,
                    reader.GetInt32(0),
                    chapter,
                    reader.GetInt32(1),
                    reader.GetString(2)));
            }

            return results;
        }
    }
}
