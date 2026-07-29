using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Library;

public sealed class SongLibrary
{
    private readonly LibraryDatabase _database;

    public SongLibrary(LibraryDatabase database)
    {
        _database = database;
    }

    public SongRecord Create(SongDraft draft)
    {
        var id = Guid.NewGuid();
        var updatedAt = DateTimeOffset.UtcNow;
        const int revision = 1;

        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                INSERT INTO songs (id, title, search_text, payload, category, revision, updated_at)
                VALUES ($id, $title, $searchText, $payload, $category, $revision, $updatedAt);
                """;
            command.Parameters.AddWithValue("$id", id.ToString());
            command.Parameters.AddWithValue("$title", draft.Title);
            command.Parameters.AddWithValue("$searchText", Normalize(draft.Title));
            command.Parameters.AddWithValue("$payload", SerializePayload(draft));
            command.Parameters.AddWithValue("$category", (object?)draft.Category ?? DBNull.Value);
            command.Parameters.AddWithValue("$revision", revision);
            command.Parameters.AddWithValue("$updatedAt", updatedAt.ToString("o"));
            command.ExecuteNonQuery();
        }

        return new SongRecord(
            id,
            draft.Title,
            draft.Author,
            draft.Composer,
            draft.Publisher,
            draft.Copyright,
            draft.Ccli,
            draft.Year,
            draft.Key,
            draft.Category,
            draft.Sections,
            draft.Sequence,
            revision,
            updatedAt,
            null);
    }

    public SongRecord? Find(Guid id)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                SELECT id, title, payload, revision, updated_at, deleted_at, category
                FROM songs
                WHERE id = $id;
                """;
            command.Parameters.AddWithValue("$id", id.ToString());

            using var reader = command.ExecuteReader();
            return reader.Read() ? ReadRecord(reader) : null;
        }
    }

    public IReadOnlyList<SongSummary> Search(string? titleFilter)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            if (string.IsNullOrWhiteSpace(titleFilter))
            {
                command.CommandText = "SELECT id, title, category FROM songs WHERE deleted_at IS NULL ORDER BY title COLLATE NOCASE;";
            }
            else
            {
                command.CommandText = """
                    SELECT id, title, category
                    FROM songs
                    WHERE deleted_at IS NULL AND search_text LIKE $pattern
                    ORDER BY title COLLATE NOCASE;
                    """;
                command.Parameters.AddWithValue("$pattern", $"%{Normalize(titleFilter)}%");
            }

            using var reader = command.ExecuteReader();
            var results = new List<SongSummary>();
            while (reader.Read())
            {
                results.Add(new SongSummary(
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2)));
            }

            return results;
        }
    }

    public SongRecord Update(Guid id, int expectedRevision, SongDraft draft)
    {
        var revision = expectedRevision + 1;
        var updatedAt = DateTimeOffset.UtcNow;

        DateTimeOffset? deletedAt;
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                UPDATE songs
                SET title = $title, search_text = $searchText, payload = $payload, category = $category,
                    revision = $revision, updated_at = $updatedAt
                WHERE id = $id AND revision = $expectedRevision
                RETURNING deleted_at;
                """;
            command.Parameters.AddWithValue("$title", draft.Title);
            command.Parameters.AddWithValue("$searchText", Normalize(draft.Title));
            command.Parameters.AddWithValue("$payload", SerializePayload(draft));
            command.Parameters.AddWithValue("$category", (object?)draft.Category ?? DBNull.Value);
            command.Parameters.AddWithValue("$revision", revision);
            command.Parameters.AddWithValue("$updatedAt", updatedAt.ToString("o"));
            command.Parameters.AddWithValue("$id", id.ToString());
            command.Parameters.AddWithValue("$expectedRevision", expectedRevision);

            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                throw new ConcurrencyException(id);
            }

            deletedAt = reader.IsDBNull(0) ? (DateTimeOffset?)null : ParseTimestamp(reader.GetString(0));
        }

        return new SongRecord(
            id,
            draft.Title,
            draft.Author,
            draft.Composer,
            draft.Publisher,
            draft.Copyright,
            draft.Ccli,
            draft.Year,
            draft.Key,
            draft.Category,
            draft.Sections,
            draft.Sequence,
            revision,
            updatedAt,
            deletedAt);
    }

    public void Delete(Guid id)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = "UPDATE songs SET deleted_at = $deletedAt WHERE id = $id;";
            command.Parameters.AddWithValue("$deletedAt", DateTimeOffset.UtcNow.ToString("o"));
            command.Parameters.AddWithValue("$id", id.ToString());
            command.ExecuteNonQuery();
        }
    }

    private static SongRecord ReadRecord(SqliteDataReader reader)
    {
        var id = Guid.Parse(reader.GetString(0));
        var title = reader.GetString(1);
        var payload = JsonSerializer.Deserialize<SongPayload>(reader.GetString(2))!;
        var revision = reader.GetInt32(3);
        var updatedAt = ParseTimestamp(reader.GetString(4));
        var deletedAt = reader.IsDBNull(5) ? (DateTimeOffset?)null : ParseTimestamp(reader.GetString(5));
        var category = reader.IsDBNull(6) ? null : reader.GetString(6);

        var sections = payload.Sections
            .Select(section => new SongSection(section.Key, section.Label, section.Slides))
            .ToArray();

        return new SongRecord(
            id,
            title,
            payload.Author,
            payload.Composer,
            payload.Publisher,
            payload.Copyright,
            payload.Ccli,
            payload.Year,
            payload.Key,
            category,
            sections,
            payload.Sequence,
            revision,
            updatedAt,
            deletedAt);
    }

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string Normalize(string title) => title.ToLowerInvariant();

    private static string SerializePayload(SongDraft draft)
    {
        var payload = new SongPayload(
            draft.Author,
            draft.Composer,
            draft.Publisher,
            draft.Copyright,
            draft.Ccli,
            draft.Year,
            draft.Key,
            draft.Sections.Select(section => new SongSectionPayload(section.Key, section.Label, section.Slides.ToList())).ToList(),
            draft.Sequence.ToList());

        return JsonSerializer.Serialize(payload);
    }
}

file sealed record SongPayload(
    string? Author,
    string? Composer,
    string? Publisher,
    string? Copyright,
    string? Ccli,
    int? Year,
    string? Key,
    List<SongSectionPayload> Sections,
    List<string> Sequence);

file sealed record SongSectionPayload(string Key, string Label, List<SlideSnapshot> Slides);
