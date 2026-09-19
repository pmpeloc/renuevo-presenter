using Microsoft.Data.Sqlite;

namespace RenuevoPresenter.Host.Data;

public sealed record MediaRecord(
    string Id, string Hash, string Kind, string OriginalName, string? File,
    string Status, string? Error, string UpdatedAt, bool LocalOnly = false);

public sealed class MediaStore(Database db)
{
    public event Action<string>? Changed;

    public MediaRecord Create(string hash, string kind, string originalName)
    {
        var media = new MediaRecord(Guid.NewGuid().ToString("N"), hash, kind, originalName, null,
            "pending", null, Now());
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO media (id, hash, kind, original_name, file, status, error, updated_at)
                VALUES ($id, $hash, $kind, $originalName, NULL, 'pending', NULL, $updatedAt)
                """);
            command.Parameters.AddWithValue("$id", media.Id);
            command.Parameters.AddWithValue("$hash", media.Hash);
            command.Parameters.AddWithValue("$kind", media.Kind);
            command.Parameters.AddWithValue("$originalName", media.OriginalName);
            command.Parameters.AddWithValue("$updatedAt", media.UpdatedAt);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(media.Id);
        return media;
    }

    public void SetProcessing(string id) => SetStatus(id, "processing", file: null, error: null);

    public void SetReady(string id, string file) => SetStatus(id, "ready", file, error: null);

    public void SetError(string id, string error) => SetStatus(id, "error", file: null, error: error);

    private void SetStatus(string id, string status, string? file, string? error)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                UPDATE media SET status = $status, file = COALESCE($file, file), error = $error, updated_at = $updatedAt
                WHERE id = $id
                """);
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$status", status);
            command.Parameters.AddWithValue("$file", (object?)file ?? DBNull.Value);
            command.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
            command.Parameters.AddWithValue("$updatedAt", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    public MediaRecord? Get(string id) => QueryOne("id = $value", id);

    public MediaRecord? GetByHash(string hash) => QueryOne("hash = $value", hash);

    public MediaRecord? NextPending()
    {
        using var command = db.Command(
            $"SELECT {Columns} FROM media WHERE status = 'pending' ORDER BY updated_at, id LIMIT 1");
        using var reader = command.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public IReadOnlyList<MediaRecord> List(string kind)
    {
        using var command = db.Command(
            $"SELECT {Columns} FROM media WHERE kind = $kind ORDER BY updated_at DESC, id DESC");
        command.Parameters.AddWithValue("$kind", kind);
        using var reader = command.ExecuteReader();
        var results = new List<MediaRecord>();
        while (reader.Read())
        {
            results.Add(Map(reader));
        }
        return results;
    }

    private const string Columns = "id, hash, kind, original_name, file, status, error, updated_at, local_only";

    private MediaRecord? QueryOne(string where, string value)
    {
        using var command = db.Command($"SELECT {Columns} FROM media WHERE {where}");
        command.Parameters.AddWithValue("$value", value);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    // --- soporte de sincronización ---

    /// <summary>Marca un medio como "solo en esta computadora" (supera el límite de subida).</summary>
    public void MarkLocalOnly(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command("UPDATE media SET local_only = 1, dirty = 0 WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    /// <summary>Listos para subir: convertidos localmente y aún no sincronizados.</summary>
    public IReadOnlyList<MediaRecord> ListDirtyReady()
    {
        using var command = db.Command(
            $"SELECT {Columns} FROM media WHERE dirty = 1 AND status = 'ready' AND local_only = 0 ORDER BY updated_at");
        using var reader = command.ExecuteReader();
        var results = new List<MediaRecord>();
        while (reader.Read())
        {
            results.Add(Map(reader));
        }
        return results;
    }

    public int CountDirtyReady()
    {
        using var command = db.Command(
            "SELECT COUNT(*) FROM media WHERE dirty = 1 AND status = 'ready' AND local_only = 0");
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public void MarkSynced(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command("UPDATE media SET dirty = 0 WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Registra un medio que llegó de la nube (archivo ya descargado): queda limpio.
    /// Los videos entran 'pending' para que la cola verifique que esta máquina
    /// decodifica su códec (otra compu pudo subirlo en HEVC).
    /// </summary>
    public void ApplyRemote(string id, string hash, string kind, string originalName, string file)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO media (id, hash, kind, original_name, file, status, error, updated_at, dirty)
                VALUES ($id, $hash, $kind, $originalName, $file, $status, NULL, $updatedAt, 0)
                ON CONFLICT(hash) DO NOTHING
                """);
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$hash", hash);
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$originalName", originalName);
            command.Parameters.AddWithValue("$file", file);
            command.Parameters.AddWithValue("$status", kind == "video" ? "pending" : "ready");
            command.Parameters.AddWithValue("$updatedAt", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    /// <summary>Vuelve a encolar los videos listos para re-verificar su códec (arranque sin HEVC).</summary>
    public int RequeueReadyVideos()
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "UPDATE media SET status = 'pending' WHERE kind = 'video' AND status = 'ready' AND file IS NOT NULL");
            return command.ExecuteNonQuery();
        }
    }

    private static MediaRecord Map(SqliteDataReader reader) => new(
        reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5),
        reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetString(7),
        reader.GetInt32(8) == 1);

    private static string Now() => DateTime.UtcNow.ToString("O");
}
