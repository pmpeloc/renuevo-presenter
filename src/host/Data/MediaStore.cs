using Microsoft.Data.Sqlite;

namespace RenuevoPresenter.Host.Data;

public sealed record MediaRecord(
    string Id, string Hash, string Kind, string OriginalName, string? File,
    string Status, string? Error, string UpdatedAt, bool LocalOnly = false,
    bool Removed = false, string? FolderId = null,
    string CreatedAt = "", int Uses = 0, string Tags = "");

public sealed record MediaFolder(string Id, string Name);

// Documento de carpetas que viaja a la nube (app_settings 'media_folders'). Cada
// entrada lleva su fecha: al sincronizar gana la más nueva entrada por entrada,
// así dos compus pueden cambiar cosas distintas sin pisarse.
public sealed record FolderEntry(string Name, int Position, string UpdatedAt, bool Deleted);

public sealed record FolderItem(string? FolderId, string UpdatedAt);

public sealed record FolderDoc(SortedDictionary<string, FolderEntry> Folders, SortedDictionary<string, FolderItem> Items);

// Etiquetas de un medio, separadas por coma. Van en su propio documento ('media_tags'):
// una compu con una versión anterior reescribe el de carpetas y las perdería.
public sealed record TagEntry(string Tags, string UpdatedAt);

/// <summary>Fondo propio de una canción, tal como viaja a la nube.</summary>
public sealed record SongBackgroundEntry(string Hash, string UpdatedAt);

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
                INSERT INTO media (id, hash, kind, original_name, file, status, error, updated_at, created_at)
                VALUES ($id, $hash, $kind, $originalName, NULL, 'pending', NULL, $updatedAt, $updatedAt)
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

    public MediaRecord? Get(string id) => QueryOne("id = $value AND removed = 0", id);

    /// <summary>Incluye los eliminados en esta compu (Removed): así la sync no los vuelve a bajar.</summary>
    public MediaRecord? GetByHash(string hash) => QueryOne("hash = $value", hash);

    public MediaRecord? NextPending()
    {
        using var command = db.Command(
            $"SELECT {Columns} FROM media WHERE status = 'pending' AND removed = 0 ORDER BY updated_at, id LIMIT 1");
        using var reader = command.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public IReadOnlyList<MediaRecord> List(string kind)
    {
        using var command = db.Command(
            $"SELECT {Columns} FROM media WHERE kind = $kind AND removed = 0 ORDER BY updated_at DESC, id DESC");
        command.Parameters.AddWithValue("$kind", kind);
        using var reader = command.ExecuteReader();
        var results = new List<MediaRecord>();
        while (reader.Read())
        {
            results.Add(Map(reader));
        }
        return results;
    }

    // la carpeta se resuelve por hash (igual en todas las compus) y solo si la carpeta sigue viva
    private const string Columns =
        """
        id, hash, kind, original_name, file, status, error, updated_at, local_only, removed,
        (SELECT i.folder_id FROM media_folder_items i JOIN media_folders f ON f.id = i.folder_id AND f.deleted = 0
         WHERE i.hash = media.hash),
        created_at, (SELECT COUNT(*) FROM media_use_days u WHERE u.hash = substr(media.hash, 1, 12)),
        (SELECT t.tags FROM media_tags t WHERE t.hash = media.hash)
        """;

    private MediaRecord? QueryOne(string where, string value)
    {
        using var command = db.Command($"SELECT {Columns} FROM media WHERE {where}");
        command.Parameters.AddWithValue("$value", value);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    // --- eliminar solo en esta computadora ---

    /// <summary>Oculta el medio acá sin tocar la nube ni la otra compu (los archivos los borra quien llama).</summary>
    public void Remove(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command("UPDATE media SET removed = 1 WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    /// <summary>Hashes de lo eliminado en esta compu (para limpiar archivos que quedaron trabados).</summary>
    public IReadOnlyList<string> ListRemovedHashes()
    {
        using var command = db.Command("SELECT hash FROM media WHERE removed = 1");
        using var reader = command.ExecuteReader();
        var results = new List<string>();
        while (reader.Read())
        {
            results.Add(reader.GetString(0));
        }
        return results;
    }

    /// <summary>El operador volvió a subir un archivo eliminado: vuelve a la cola de optimización.</summary>
    public void Revive(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "UPDATE media SET removed = 0, status = 'pending', error = NULL, updated_at = $updatedAt WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$updatedAt", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    // --- carpetas ---

    public IReadOnlyList<MediaFolder> ListFolders()
    {
        using var command = db.Command("SELECT id, name FROM media_folders WHERE deleted = 0 ORDER BY position, name, id");
        using var reader = command.ExecuteReader();
        var results = new List<MediaFolder>();
        while (reader.Read())
        {
            results.Add(new MediaFolder(reader.GetString(0), reader.GetString(1)));
        }
        return results;
    }

    public MediaFolder CreateFolder(string name)
    {
        var folder = new MediaFolder(Guid.NewGuid().ToString("N"), name);
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO media_folders (id, name, position, updated_at)
                VALUES ($id, $name, (SELECT COALESCE(MAX(position) + 1, 0) FROM media_folders), $updatedAt)
                """);
            command.Parameters.AddWithValue("$id", folder.Id);
            command.Parameters.AddWithValue("$name", name);
            command.Parameters.AddWithValue("$updatedAt", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(folder.Id);
        return folder;
    }

    public void RenameFolder(string id, string name) => UpdateFolder("name = $value", id, name);

    /// <summary>Borra la carpeta, no sus medios: quedan sin carpeta.</summary>
    public void DeleteFolder(string id) => UpdateFolder("deleted = $value", id, 1);

    public void ReorderFolders(IReadOnlyList<string> ids)
    {
        lock (db.WriteLock)
        {
            for (var index = 0; index < ids.Count; index++)
            {
                // solo las que cambian de lugar: el resto conserva su fecha para la sync
                using var command = db.Command(
                    "UPDATE media_folders SET position = $position, updated_at = $updatedAt WHERE id = $id AND position <> $position");
                command.Parameters.AddWithValue("$id", ids[index]);
                command.Parameters.AddWithValue("$position", index);
                command.Parameters.AddWithValue("$updatedAt", Now());
                command.ExecuteNonQuery();
            }
        }
        Changed?.Invoke("folders");
    }

    private void UpdateFolder(string set, string id, object value)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command($"UPDATE media_folders SET {set}, updated_at = $updatedAt WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$value", value);
            command.Parameters.AddWithValue("$updatedAt", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    /// <summary>Mueve el medio a una carpeta (null = sin carpeta).</summary>
    public void SetFolder(string id, string? folderId) => SetFolder([id], folderId);

    /// <summary>Mueve varios de una sola vez, con un solo aviso.</summary>
    public void SetFolder(IReadOnlyCollection<string> ids, string? folderId)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO media_folder_items (hash, folder_id, updated_at)
                SELECT hash, $folderId, $updatedAt FROM media WHERE id IN (SELECT value FROM json_each($ids))
                ON CONFLICT(hash) DO UPDATE SET folder_id = excluded.folder_id, updated_at = excluded.updated_at
                """);
            command.Parameters.AddWithValue("$ids", System.Text.Json.JsonSerializer.Serialize(ids));
            command.Parameters.AddWithValue("$folderId", (object?)folderId ?? DBNull.Value);
            command.Parameters.AddWithValue("$updatedAt", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke("folders");
    }

    /// <summary>Todo lo de carpetas tal como viaja a la nube (incluye borradas y medios que esta compu no tiene).</summary>
    public FolderDoc ExportFolders()
    {
        var doc = new FolderDoc([], []);
        using (var command = db.Command("SELECT id, name, position, updated_at, deleted FROM media_folders"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                doc.Folders[reader.GetString(0)] = new FolderEntry(
                    reader.GetString(1), reader.GetInt32(2), reader.GetString(3), reader.GetInt32(4) == 1);
            }
        }
        using (var command = db.Command("SELECT hash, folder_id, updated_at FROM media_folder_items"))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                doc.Items[reader.GetString(0)] = new FolderItem(
                    reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetString(2));
            }
        }
        return doc;
    }

    /// <summary>Aplica del remoto solo las entradas más nuevas que las locales y devuelve el resultado combinado.</summary>
    public FolderDoc MergeFolders(FolderDoc remote)
    {
        FolderDoc local;
        var applied = false;
        lock (db.WriteLock)
        {
            local = ExportFolders(); // dentro del lock: un cambio local simultáneo no queda pisado
            foreach (var (id, entry) in remote.Folders)
            {
                if (local.Folders.TryGetValue(id, out var mine) && string.CompareOrdinal(entry.UpdatedAt, mine.UpdatedAt) <= 0)
                {
                    continue;
                }
                using var command = db.Command(
                    """
                    INSERT INTO media_folders (id, name, position, updated_at, deleted)
                    VALUES ($id, $name, $position, $updatedAt, $deleted)
                    ON CONFLICT(id) DO UPDATE SET name = excluded.name, position = excluded.position,
                        updated_at = excluded.updated_at, deleted = excluded.deleted
                    """);
                command.Parameters.AddWithValue("$id", id);
                command.Parameters.AddWithValue("$name", entry.Name);
                command.Parameters.AddWithValue("$position", entry.Position);
                command.Parameters.AddWithValue("$updatedAt", entry.UpdatedAt);
                command.Parameters.AddWithValue("$deleted", entry.Deleted ? 1 : 0);
                command.ExecuteNonQuery();
                applied = true;
            }
            foreach (var (hash, item) in remote.Items)
            {
                if (local.Items.TryGetValue(hash, out var mine) && string.CompareOrdinal(item.UpdatedAt, mine.UpdatedAt) <= 0)
                {
                    continue;
                }
                using var command = db.Command(
                    """
                    INSERT INTO media_folder_items (hash, folder_id, updated_at) VALUES ($hash, $folderId, $updatedAt)
                    ON CONFLICT(hash) DO UPDATE SET folder_id = excluded.folder_id, updated_at = excluded.updated_at
                    """);
                command.Parameters.AddWithValue("$hash", hash);
                command.Parameters.AddWithValue("$folderId", (object?)item.FolderId ?? DBNull.Value);
                command.Parameters.AddWithValue("$updatedAt", item.UpdatedAt);
                command.ExecuteNonQuery();
                applied = true;
            }
        }
        if (!applied)
        {
            return local;
        }
        Changed?.Invoke("folders");
        return ExportFolders();
    }

    // --- usos y etiquetas ---

    /// <summary>
    /// Anota que el fondo se usó ese día (una vez por día: cuenta reuniones, no toques). Sin avisar: con
    /// el orden "más usados" la lista no se reacomoda bajo el mouse justo cuando el operador elige.
    /// </summary>
    public void RecordUse(string hash, DateOnly day)
    {
        lock (db.WriteLock)
        {
            PutUse(hash[..Math.Min(UseKey, hash.Length)], day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private const int UseKey = 12; // alcanza para distinguir los medios, y el documento que viaja pesa poco

    private void PutUse(string hash, string day)
    {
        using var command = db.Command("INSERT OR IGNORE INTO media_use_days (hash, day) VALUES ($hash, $day)");
        command.Parameters.AddWithValue("$hash", hash);
        command.Parameters.AddWithValue("$day", day);
        command.ExecuteNonQuery();
    }

    /// <summary>Junta los usos de todas las compus: por día, qué fondos se usaron. Nada se pisa, solo se suma.</summary>
    public SortedDictionary<string, SortedSet<string>> MergeUses(SortedDictionary<string, SortedSet<string>> remote)
    {
        var merged = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        lock (db.WriteLock)
        {
            foreach (var (day, hashes) in remote)
            {
                foreach (var hash in hashes)
                {
                    PutUse(hash, day);
                }
            }
            using var command = db.Command("SELECT day, hash FROM media_use_days");
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!merged.TryGetValue(reader.GetString(0), out var hashes))
                {
                    merged[reader.GetString(0)] = hashes = new SortedSet<string>(StringComparer.Ordinal);
                }
                hashes.Add(reader.GetString(1));
            }
        }
        return merged;
    }

    public void SetTags(string id, IEnumerable<string> tags)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT INTO media_tags (hash, tags, updated_at)
                SELECT hash, $tags, $updatedAt FROM media WHERE id = $id
                ON CONFLICT(hash) DO UPDATE SET tags = excluded.tags, updated_at = excluded.updated_at
                """);
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$tags", JoinTags(tags));
            command.Parameters.AddWithValue("$updatedAt", Now());
            command.ExecuteNonQuery();
        }
        Changed?.Invoke(id);
    }

    private static string JoinTags(IEnumerable<string> tags) => string.Join(',', tags
        .Select(t => t.Replace(',', ' ').Trim())
        .Where(t => t.Length > 0)
        .Distinct(StringComparer.CurrentCultureIgnoreCase));

    /// <summary>Todas las etiquetas tal como viajan a la nube (incluye medios que esta compu no tiene).</summary>
    public SortedDictionary<string, TagEntry> ExportTags()
    {
        var all = new SortedDictionary<string, TagEntry>();
        using var command = db.Command("SELECT hash, tags, updated_at FROM media_tags");
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            all[reader.GetString(0)] = new TagEntry(reader.GetString(1), reader.GetString(2));
        }
        return all;
    }

    /// <summary>Igual que las carpetas: gana la entrada más nueva, medio por medio.</summary>
    public SortedDictionary<string, TagEntry> MergeTags(SortedDictionary<string, TagEntry> remote)
    {
        SortedDictionary<string, TagEntry> merged;
        var applied = false;
        lock (db.WriteLock)
        {
            merged = ExportTags();
            foreach (var (hash, entry) in remote)
            {
                if (merged.TryGetValue(hash, out var mine) && string.CompareOrdinal(entry.UpdatedAt, mine.UpdatedAt) <= 0)
                {
                    continue;
                }
                using var command = db.Command(
                    """
                    INSERT INTO media_tags (hash, tags, updated_at) VALUES ($hash, $tags, $updatedAt)
                    ON CONFLICT(hash) DO UPDATE SET tags = excluded.tags, updated_at = excluded.updated_at
                    """);
                command.Parameters.AddWithValue("$hash", hash);
                command.Parameters.AddWithValue("$tags", entry.Tags);
                command.Parameters.AddWithValue("$updatedAt", entry.UpdatedAt);
                command.ExecuteNonQuery();
                merged[hash] = entry;
                applied = true;
            }
        }
        if (applied)
        {
            Changed?.Invoke("tags");
        }
        return merged;
    }

    // --- fondo propio de cada canción ---

    /// <summary>Hash del fondo elegido para la canción, o null si no tiene.</summary>
    public string? SongBackground(string songId)
    {
        using var command = db.Command("SELECT hash FROM song_backgrounds WHERE song_id = $id AND hash <> ''");
        command.Parameters.AddWithValue("$id", songId);
        return command.ExecuteScalar() as string;
    }

    public void SetSongBackground(string songId, string? hash)
    {
        lock (db.WriteLock)
        {
            PutSongBackground(songId, new SongBackgroundEntry(hash ?? "", Now()));
        }
        Changed?.Invoke("backgrounds");
    }

    private void PutSongBackground(string songId, SongBackgroundEntry entry)
    {
        using var command = db.Command(
            """
            INSERT INTO song_backgrounds (song_id, hash, updated_at) VALUES ($id, $hash, $updatedAt)
            ON CONFLICT(song_id) DO UPDATE SET hash = excluded.hash, updated_at = excluded.updated_at
            """);
        command.Parameters.AddWithValue("$id", songId);
        command.Parameters.AddWithValue("$hash", entry.Hash);
        command.Parameters.AddWithValue("$updatedAt", entry.UpdatedAt);
        command.ExecuteNonQuery();
    }

    /// <summary>Igual que las etiquetas: gana la elección más nueva, canción por canción (hash vacío = se la sacaron).</summary>
    public SortedDictionary<string, SongBackgroundEntry> MergeSongBackgrounds(SortedDictionary<string, SongBackgroundEntry> remote)
    {
        var merged = new SortedDictionary<string, SongBackgroundEntry>();
        var applied = false;
        lock (db.WriteLock)
        {
            using (var command = db.Command("SELECT song_id, hash, updated_at FROM song_backgrounds"))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    merged[reader.GetString(0)] = new SongBackgroundEntry(reader.GetString(1), reader.GetString(2));
                }
            }
            foreach (var (songId, entry) in remote)
            {
                if (merged.TryGetValue(songId, out var mine) && string.CompareOrdinal(entry.UpdatedAt, mine.UpdatedAt) <= 0)
                {
                    continue;
                }
                PutSongBackground(songId, entry);
                merged[songId] = entry;
                applied = true;
            }
        }
        if (applied)
        {
            Changed?.Invoke("backgrounds");
        }
        return merged;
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
            $"SELECT {Columns} FROM media WHERE dirty = 1 AND status = 'ready' AND local_only = 0 AND removed = 0 ORDER BY updated_at");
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
            "SELECT COUNT(*) FROM media WHERE dirty = 1 AND status = 'ready' AND local_only = 0 AND removed = 0");
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>Los que pasan el límite de 50 MB de la nube y por eso no llegan a las demás compus.</summary>
    public int CountLocalOnly()
    {
        using var command = db.Command("SELECT COUNT(*) FROM media WHERE local_only = 1 AND removed = 0");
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
                INSERT INTO media (id, hash, kind, original_name, file, status, error, updated_at, created_at, dirty)
                VALUES ($id, $hash, $kind, $originalName, $file, $status, NULL, $updatedAt, $updatedAt, 0)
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

    public int RequeueProcessing()
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "UPDATE media SET status = 'pending' WHERE status = 'processing' AND removed = 0");
            return command.ExecuteNonQuery();
        }
    }

    private static MediaRecord Map(SqliteDataReader reader) => new(
        reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
        reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5),
        reader.IsDBNull(6) ? null : reader.GetString(6), reader.GetString(7),
        reader.GetInt32(8) == 1, reader.GetInt32(9) == 1,
        reader.IsDBNull(10) ? null : reader.GetString(10),
        reader.IsDBNull(11) ? reader.GetString(7) : reader.GetString(11), reader.GetInt32(12),
        reader.IsDBNull(13) ? "" : reader.GetString(13));

    private static string Now() => DateTime.UtcNow.ToString("O");
}
