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

    // Base que no coincide con ninguna versión real: al subirla, la sync mira primero qué hay en la nube.
    private const string NeverSynced = "1970-01-01T00:00:00+00:00";

    /// <summary>Crea una canción con un id que otra compu también puede haber usado (o recupera la borrada).
    /// Si ya existe no cambia nada.</summary>
    public SongRecord CreateWithId(string id, string title, string lyrics)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO songs (id, title, lyrics, title_norm, lyrics_norm, updated_at, remote_updated_at)
                VALUES ($id, $title, $lyrics, $titleNorm, $lyricsNorm, $updatedAt, $never)
                ON CONFLICT(id) DO UPDATE SET
                    title = $title, lyrics = $lyrics, title_norm = $titleNorm, lyrics_norm = $lyricsNorm,
                    updated_at = $updatedAt, deleted_at = NULL, dirty = 1
                WHERE deleted_at IS NOT NULL
                """);
            Bind(command, new SongRecord(id, title, lyrics, Now()));
            command.Parameters.AddWithValue("$never", NeverSynced);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
        return Get(id)!;
    }

    public IReadOnlyList<SongRecord> All()
    {
        using var command = db.Command("SELECT id, title, lyrics, updated_at FROM songs WHERE deleted_at IS NULL");
        using var reader = command.ExecuteReader();
        var all = new List<SongRecord>();
        while (reader.Read())
        {
            all.Add(new SongRecord(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }
        return all;
    }

    /// <summary>Aviso único al final de una importación masiva.</summary>
    public void NotifyBulkChange() => Changed?.Invoke("");

    // --- soporte de sincronización ---

    public sealed record SongSyncRow(
        string Id, string Title, string Lyrics, string UpdatedAt, string? DeletedAt,
        bool Dirty, string? RemoteUpdatedAt);

    public IReadOnlyList<SongSyncRow> ListDirty()
    {
        using var command = db.Command(
            "SELECT id, title, lyrics, updated_at, deleted_at, dirty, remote_updated_at FROM songs WHERE dirty = 1");
        using var reader = command.ExecuteReader();
        var rows = new List<SongSyncRow>();
        while (reader.Read())
        {
            rows.Add(MapSyncRow(reader));
        }
        return rows;
    }

    public SongSyncRow? GetSyncRow(string id)
    {
        using var command = db.Command(
            "SELECT id, title, lyrics, updated_at, deleted_at, dirty, remote_updated_at FROM songs WHERE id = $id");
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? MapSyncRow(reader) : null;
    }

    public int CountDirty()
    {
        using var command = db.Command("SELECT COUNT(*) FROM songs WHERE dirty = 1");
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public void MarkSynced(string id, string remoteUpdatedAt)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "UPDATE songs SET dirty = 0, remote_updated_at = $remote WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$remote", remoteUpdatedAt);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>Aplica una versión remota tal cual (pull o resolución "la otra"): queda limpia.</summary>
    public void ApplyRemote(string id, string title, string lyrics, string remoteUpdatedAt, string? deletedAt)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO songs (id, title, lyrics, title_norm, lyrics_norm, updated_at, deleted_at, dirty, remote_updated_at)
                VALUES ($id, $title, $lyrics, $titleNorm, $lyricsNorm, $updatedAt, $deletedAt, 0, $updatedAt)
                ON CONFLICT(id) DO UPDATE SET
                    title = $title, lyrics = $lyrics, title_norm = $titleNorm, lyrics_norm = $lyricsNorm,
                    updated_at = $updatedAt, deleted_at = $deletedAt, dirty = 0, remote_updated_at = $updatedAt
                """);
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$title", title);
            command.Parameters.AddWithValue("$lyrics", lyrics);
            command.Parameters.AddWithValue("$titleNorm", Normalize(title));
            command.Parameters.AddWithValue("$lyricsNorm", NormalizeLyrics(lyrics));
            command.Parameters.AddWithValue("$updatedAt", remoteUpdatedAt);
            command.Parameters.AddWithValue("$deletedAt", (object?)deletedAt ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    private static SongSyncRow MapSyncRow(SqliteDataReader reader) => new(
        reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetInt32(5) == 1,
        reader.IsDBNull(6) ? null : reader.GetString(6));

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
                    lyrics_norm = $lyricsNorm, updated_at = $updatedAt, dirty = 1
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
            using var command = db.Command("UPDATE songs SET deleted_at = $now, updated_at = $now, dirty = 1 WHERE id = $id");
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
        command.Parameters.AddWithValue("$lyricsNorm", NormalizeLyrics(song.Lyrics));
        command.Parameters.AddWithValue("$updatedAt", song.UpdatedAt);
    }

    private static string Now() => DateTime.UtcNow.ToString("O");

    // Marcas de formato dentro de la letra ([b], [color=#RRGGBB], [size=150]…). Misma
    // gramática que src/ui/src/lib/richText.ts: si cambia una, cambiar la otra.
    private static readonly System.Text.RegularExpressions.Regex Markup = new(
        @"\[(?:b|i|u|color=#[0-9A-Fa-f]{6}|size=(\d{2,3})|/(?:b|i|u|color|size))\]",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>La letra sin marcas de formato: "San[b]to[/b]" se busca como "santo".</summary>
    public static string StripMarkup(string lyrics) => Markup.Replace(lyrics, match =>
        match.Groups[1].Success && int.Parse(match.Groups[1].Value) is < 25 or > 400 ? match.Value : "");

    private static string NormalizeLyrics(string lyrics) => Normalize(StripMarkup(lyrics));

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
