using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Renuevo.Presenter.Library;

public sealed class PlaylistLibrary
{
    private readonly LibraryDatabase _database;

    public PlaylistLibrary(LibraryDatabase database)
    {
        _database = database;
    }

    public PlaylistRecord Create(string name)
    {
        var id = Guid.NewGuid();
        var updatedAt = DateTimeOffset.UtcNow;

        using var command = _database.Connection.CreateCommand();
        command.CommandText = "INSERT INTO playlists (id, name, updated_at) VALUES ($id, $name, $updatedAt);";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$updatedAt", updatedAt.ToString("o"));
        command.ExecuteNonQuery();

        return new PlaylistRecord(id, name, updatedAt, Array.Empty<PlaylistItemRecord>());
    }

    public IReadOnlyList<PlaylistSummary> List()
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = "SELECT id, name, updated_at FROM playlists WHERE deleted_at IS NULL ORDER BY updated_at DESC;";

        using var reader = command.ExecuteReader();
        var results = new List<PlaylistSummary>();
        while (reader.Read())
        {
            results.Add(new PlaylistSummary(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                ParseTimestamp(reader.GetString(2))));
        }

        return results;
    }

    public PlaylistRecord? Find(Guid id)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = "SELECT name, updated_at FROM playlists WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        string name;
        DateTimeOffset updatedAt;

        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read())
            {
                return null;
            }

            name = reader.GetString(0);
            updatedAt = ParseTimestamp(reader.GetString(1));
        }

        return new PlaylistRecord(id, name, updatedAt, FindItems(id));
    }

    private IReadOnlyList<PlaylistItemRecord> FindItems(Guid playlistId)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = """
            SELECT id, position, item_type, item_ref
            FROM playlist_items
            WHERE playlist_id = $playlistId
            ORDER BY position ASC;
            """;
        command.Parameters.AddWithValue("$playlistId", playlistId.ToString());

        using var reader = command.ExecuteReader();
        var results = new List<PlaylistItemRecord>();
        while (reader.Read())
        {
            results.Add(new PlaylistItemRecord(
                Guid.Parse(reader.GetString(0)),
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetString(3)));
        }

        return results;
    }

    public PlaylistItemRecord AddItem(Guid playlistId, PlaylistItemDraft item)
    {
        var id = Guid.NewGuid();

        using var nextPosition = _database.Connection.CreateCommand();
        nextPosition.CommandText = "SELECT COALESCE(MAX(position), -1) + 1 FROM playlist_items WHERE playlist_id = $playlistId;";
        nextPosition.Parameters.AddWithValue("$playlistId", playlistId.ToString());
        var position = Convert.ToInt32(nextPosition.ExecuteScalar());

        using var insert = _database.Connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO playlist_items (id, playlist_id, position, item_type, item_ref)
            VALUES ($id, $playlistId, $position, $itemType, $itemRef);
            """;
        insert.Parameters.AddWithValue("$id", id.ToString());
        insert.Parameters.AddWithValue("$playlistId", playlistId.ToString());
        insert.Parameters.AddWithValue("$position", position);
        insert.Parameters.AddWithValue("$itemType", item.ItemType);
        insert.Parameters.AddWithValue("$itemRef", item.ItemRef);
        insert.ExecuteNonQuery();

        return new PlaylistItemRecord(id, position, item.ItemType, item.ItemRef);
    }

    public void RemoveItem(Guid playlistId, Guid itemId)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = "DELETE FROM playlist_items WHERE playlist_id = $playlistId AND id = $itemId;";
        command.Parameters.AddWithValue("$playlistId", playlistId.ToString());
        command.Parameters.AddWithValue("$itemId", itemId.ToString());
        command.ExecuteNonQuery();
    }

    public void Reorder(Guid playlistId, IReadOnlyList<Guid> itemIdsInOrder)
    {
        using var transaction = _database.Connection.BeginTransaction();

        for (var index = 0; index < itemIdsInOrder.Count; index++)
        {
            using var command = _database.Connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE playlist_items SET position = $position WHERE playlist_id = $playlistId AND id = $itemId;";
            command.Parameters.AddWithValue("$position", index);
            command.Parameters.AddWithValue("$playlistId", playlistId.ToString());
            command.Parameters.AddWithValue("$itemId", itemIdsInOrder[index].ToString());
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void Delete(Guid id)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = "UPDATE playlists SET deleted_at = $deletedAt WHERE id = $id;";
        command.Parameters.AddWithValue("$deletedAt", DateTimeOffset.UtcNow.ToString("o"));
        command.Parameters.AddWithValue("$id", id.ToString());
        command.ExecuteNonQuery();
    }

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
