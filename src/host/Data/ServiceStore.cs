namespace RenuevoPresenter.Host.Data;

public sealed record ServiceItem(string Id, string Kind, string? RefId, string Title, int Position);

public sealed class ServiceStore(Database db)
{
    public event Action? Changed;

    /// <param name="beforeId">Ítem delante del cual entra; null (o uno que ya no está) = al final.</param>
    public ServiceItem Add(string kind, string? refId, string title, string? beforeId = null)
    {
        ServiceItem item;
        lock (db.WriteLock)
        {
            using var place = db.Command(
                """
                SELECT COALESCE((SELECT position FROM service_items WHERE id = $before),
                    (SELECT MAX(position) + 1 FROM service_items), 0)
                """);
            place.Parameters.AddWithValue("$before", (object?)beforeId ?? DBNull.Value);
            var position = Convert.ToInt32(place.ExecuteScalar());
            using var shift = db.Command("UPDATE service_items SET position = position + 1 WHERE position >= $position");
            shift.Parameters.AddWithValue("$position", position);
            shift.ExecuteNonQuery();
            item = new ServiceItem(Guid.NewGuid().ToString("N"), kind, refId, title, position);
            using var command = db.Command(
                "INSERT INTO service_items (id, kind, ref_id, title, position) VALUES ($id, $kind, $refId, $title, $position)");
            command.Parameters.AddWithValue("$id", item.Id);
            command.Parameters.AddWithValue("$kind", item.Kind);
            command.Parameters.AddWithValue("$refId", (object?)item.RefId ?? DBNull.Value);
            command.Parameters.AddWithValue("$title", item.Title);
            command.Parameters.AddWithValue("$position", item.Position);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke();
        return item;
    }

    /// <summary>Cambia el contenido de un ítem sin moverlo de su lugar en la lista.</summary>
    public void Replace(string itemId, string kind, string refId, string title)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "UPDATE service_items SET kind = $kind, ref_id = $refId, title = $title WHERE id = $id");
            command.Parameters.AddWithValue("$id", itemId);
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$refId", refId);
            command.Parameters.AddWithValue("$title", title);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke();
    }

    public void Remove(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command("DELETE FROM service_items WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke();
    }

    public void Clear()
    {
        lock (db.WriteLock)
        {
            db.Execute("DELETE FROM service_items");
        }
        Changed?.Invoke();
    }

    public void Reorder(IReadOnlyList<string> orderedIds)
    {
        lock (db.WriteLock)
        {
            for (var i = 0; i < orderedIds.Count; i++)
            {
                using var command = db.Command("UPDATE service_items SET position = $position WHERE id = $id");
                command.Parameters.AddWithValue("$position", i);
                command.Parameters.AddWithValue("$id", orderedIds[i]);
                command.ExecuteNonQuery();
            }
        }
        Changed?.Invoke();
    }

    public IReadOnlyList<ServiceItem> List()
    {
        using var command = db.Command(
            "SELECT id, kind, ref_id, title, position FROM service_items ORDER BY position");
        using var reader = command.ExecuteReader();
        var items = new List<ServiceItem>();
        while (reader.Read())
        {
            items.Add(new ServiceItem(reader.GetString(0), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetString(3), reader.GetInt32(4)));
        }
        return items;
    }
}
