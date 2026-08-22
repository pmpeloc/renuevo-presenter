using System.Text.RegularExpressions;

namespace RenuevoPresenter.Host.Data;

public sealed record BibleVersion(string Code, string Name);

public sealed record BibleBook(int Number, string Name, int Chapters);

public sealed record BibleVerse(int Book, int Chapter, int Verse, string Text);

public sealed record ReferenceTarget(int Book, int Chapter, int? Verse);

public sealed record BibleSearchResult(ReferenceTarget? Target, IReadOnlyList<BibleVerse> Matches);

public sealed partial class BibleStore(Database db)
{
    public IReadOnlyList<BibleVersion> Versions()
    {
        using var command = db.Command("SELECT code, name FROM bible_versions ORDER BY code");
        using var reader = command.ExecuteReader();
        var versions = new List<BibleVersion>();
        while (reader.Read())
        {
            versions.Add(new BibleVersion(reader.GetString(0), reader.GetString(1)));
        }
        return versions;
    }

    public IReadOnlyList<BibleBook> Books(string version)
    {
        using var command = db.Command(
            "SELECT book, MAX(chapter) FROM bible_verses WHERE version = $version GROUP BY book ORDER BY book");
        command.Parameters.AddWithValue("$version", version);
        using var reader = command.ExecuteReader();
        var books = new List<BibleBook>();
        while (reader.Read())
        {
            var number = reader.GetInt32(0);
            books.Add(new BibleBook(number, BibleBooks.NameOf(number), reader.GetInt32(1)));
        }
        return books;
    }

    public IReadOnlyList<BibleVerse> Verses(string version, int book, int chapter)
    {
        using var command = db.Command(
            """
            SELECT verse, text FROM bible_verses
            WHERE version = $version AND book = $book AND chapter = $chapter
            ORDER BY verse
            """);
        command.Parameters.AddWithValue("$version", version);
        command.Parameters.AddWithValue("$book", book);
        command.Parameters.AddWithValue("$chapter", chapter);
        using var reader = command.ExecuteReader();
        var verses = new List<BibleVerse>();
        while (reader.Read())
        {
            verses.Add(new BibleVerse(book, chapter, reader.GetInt32(0), reader.GetString(1)));
        }
        return verses;
    }

    public BibleSearchResult Search(string version, string query)
    {
        if (ParseReference(query) is { } target)
        {
            return new BibleSearchResult(target, []);
        }
        using var command = db.Command(
            """
            SELECT book, chapter, verse, text FROM bible_verses
            WHERE version = $version AND text_norm LIKE $q
            ORDER BY book, chapter, verse
            LIMIT 30
            """);
        command.Parameters.AddWithValue("$version", version);
        command.Parameters.AddWithValue("$q", $"%{SongStore.Normalize(query)}%");
        using var reader = command.ExecuteReader();
        var matches = new List<BibleVerse>();
        while (reader.Read())
        {
            matches.Add(new BibleVerse(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3)));
        }
        return new BibleSearchResult(null, matches);
    }

    [GeneratedRegex(@"^(.+?)\s+(\d+)(?:[\s:.]+(\d+))?$")]
    private static partial Regex ReferencePattern();

    /// <summary>"juan 3:16", "jn 3 16", "1 corintios 13" → libro/capítulo/versículo.</summary>
    public static ReferenceTarget? ParseReference(string query)
    {
        var match = ReferencePattern().Match(SongStore.Normalize(query).Trim());
        if (!match.Success || BibleBooks.Find(match.Groups[1].Value) is not { } book)
        {
            return null;
        }
        var chapter = int.Parse(match.Groups[2].Value);
        int? verse = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : null;
        return new ReferenceTarget(book, chapter, verse);
    }
}
