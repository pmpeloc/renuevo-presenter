using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace RenuevoPresenter.Host.Data;

public sealed record SongRecord(string Id, string Title, string Lyrics, string UpdatedAt);

public sealed record SongSummary(string Id, string Title, string UpdatedAt);

public sealed class SongStore(Database db)
{
    /// <summary>Se dispara con el id de la canción creada/actualizada/borrada.</summary>
    public event Action<string>? Changed;

    public SongRecord Create(string title, string lyrics, bool notify = true)
    {
        var song = new SongRecord(Guid.NewGuid().ToString("N"), title, lyrics, Now());
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO songs (id, title, lyrics, title_norm, lyrics_norm, updated_at)
                VALUES ($id, $title, $lyrics, $titleNorm, $lyricsNorm, $updatedAt)
                """);
            Bind(command, song);
            command.ExecuteNonQuery();
        }
        if (notify)
        {
            Changed?.Invoke(song.Id);
        }
        return song;
    }

    /// <summary>Aviso único al final de una importación masiva.</summary>
    public void NotifyBulkChange() => Changed?.Invoke("");

    public bool ExistsByTitle(string title)
    {
        using var command = db.Command(
            "SELECT 1 FROM songs WHERE title_norm = $title AND deleted_at IS NULL LIMIT 1");
        command.Parameters.AddWithValue("$title", Normalize(title.Trim()));
        return command.ExecuteScalar() is not null;
    }

    public void Update(string id, string title, string lyrics)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                UPDATE songs SET title = $title, lyrics = $lyrics, title_norm = $titleNorm,
                    lyrics_norm = $lyricsNorm, updated_at = $updatedAt
                WHERE id = $id AND deleted_at IS NULL
                """);
            Bind(command, new SongRecord(id, title, lyrics, Now()));
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    public void Delete(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command("UPDATE songs SET deleted_at = $now, updated_at = $now WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$now", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    public SongRecord? Get(string id)
    {
        using var command = db.Command(
            "SELECT id, title, lyrics, updated_at FROM songs WHERE id = $id AND deleted_at IS NULL");
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new SongRecord(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3))
            : null;
    }

    public IReadOnlyList<SongSummary> List(string? query, int limit = 100)
    {
        SqliteCommand command;
        if (string.IsNullOrWhiteSpace(query))
        {
            command = db.Command(
                "SELECT id, title, updated_at FROM songs WHERE deleted_at IS NULL ORDER BY title COLLATE NOCASE LIMIT $limit");
        }
        else
        {
            // coincidencias de título primero, después de letra
            command = db.Command(
                """
                SELECT id, title, updated_at FROM songs
                WHERE deleted_at IS NULL AND (title_norm LIKE $q OR lyrics_norm LIKE $q)
                ORDER BY (title_norm LIKE $q) DESC, title COLLATE NOCASE
                LIMIT $limit
                """);
            command.Parameters.AddWithValue("$q", $"%{Normalize(query)}%");
        }
        using (command)
        {
            command.Parameters.AddWithValue("$limit", limit);
            using var reader = command.ExecuteReader();
            var results = new List<SongSummary>();
            while (reader.Read())
            {
                results.Add(new SongSummary(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }
            return results;
        }
    }

    private static void Bind(SqliteCommand command, SongRecord song)
    {
        command.Parameters.AddWithValue("$id", song.Id);
        command.Parameters.AddWithValue("$title", song.Title);
        command.Parameters.AddWithValue("$lyrics", song.Lyrics);
        command.Parameters.AddWithValue("$titleNorm", Normalize(song.Title));
        command.Parameters.AddWithValue("$lyricsNorm", Normalize(song.Lyrics));
        command.Parameters.AddWithValue("$updatedAt", song.UpdatedAt);
    }

    private static string Now() => DateTime.UtcNow.ToString("O");

    /// <summary>Minúsculas y sin acentos, para búsqueda insensible en español.</summary>
    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }
        return builder.ToString();
    }
}
