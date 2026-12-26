using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Import;
using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Sync;

/// <summary>
/// Sincronización Supabase ↔ SQLite: push de cambios locales (dirty), pull
/// incremental por updated_at, conflictos decididos por el operador, medios por
/// hash a la caché y biblias por archivo en Storage. Sin internet, todo local.
/// </summary>
public sealed class SyncEngine(
    Database db,
    SongStore songs,
    MediaStore media,
    ISyncTransport transport,
    string mediaDir,
    BibleStore? bibles = null,
    Func<DisplaySettings>? getDisplay = null,
    Action<DisplaySettings>? applyDisplay = null,
    long storageLimitBytes = 1_000_000_000, // plan Free de Supabase: 1 GB de Storage
    long maxUploadBytes = 50_000_000) : IDisposable // plan Free: 50 MB por archivo
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();
    private long _storageBytes;
    private DateTime _lastStorageCheck = DateTime.MinValue;
    private DateTime _lastFullSongs = DateTime.MinValue;
    private DateTime _lastFullMedia = DateTime.MinValue;
    private DateTime _lastUses = DateTime.MinValue;

    public SyncStatus Status { get; private set; } = new(false, null, 0, 0, 0, storageLimitBytes);

    /// <summary>true cuando ya bajaron las canciones compartidas al menos una vez desde que abrió la app.</summary>
    public bool SongsPulled { get; private set; }

    public event Action<SyncStatus>? StatusChanged;

    /// <summary>El último archivo que no pudo subir o bajar, y por qué (para el monitor de recursos).</summary>
    public string? MediaProblem { get; private set; }

    public void Start()
    {
        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    await _signal.WaitAsync(TimeSpan.FromSeconds(30), _cts.Token);
                    await Task.Delay(TimeSpan.FromSeconds(1), _cts.Token); // coalescer ráfagas
                    while (_signal.CurrentCount > 0)
                    {
                        await _signal.WaitAsync(0);
                    }
                    await SyncOnceAsync();
                }
                catch (OperationCanceledException)
                {
                }
            }
        }, _cts.Token);
    }

    public void Poke() => _signal.Release();

    /// <summary>Compara todo en la próxima vuelta, no solo lo nuevo (al abrir, o al cambiar el código).</summary>
    public void PullEverything()
    {
        _lastFullSongs = _lastFullMedia = _lastUses = DateTime.MinValue;
        Poke();
    }

    public async Task SyncOnceAsync()
    {
        await _gate.WaitAsync();
        try
        {
            try
            {
                await PushSongsAsync();
                await PullSongsAsync();
                if (!SongsPulled)
                {
                    SongsPulled = true;
                    RefreshCounts(); // hay quien espera este momento; los medios pueden tardar mucho más
                }
                var mediaPushed = await PushMediaAsync();
                await PullMediaAsync();
                await SyncFoldersAsync();
                await SyncTagsAsync();
                await SyncSongBackgroundsAsync();
                await SyncUsesAsync();
                await SyncBiblesAsync();
                await SyncSettingsAsync();
                if (mediaPushed > 0 || (DateTime.UtcNow - _lastStorageCheck) > TimeSpan.FromMinutes(10))
                {
                    _storageBytes = await transport.GetStorageBytesAsync();
                    _lastStorageCheck = DateTime.UtcNow;
                }
                SetStatus(offline: false, DateTime.UtcNow.ToString("O"));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException)
            {
                SetStatus(offline: true, Status.LastSync, await transport.IsServerMissingAsync());
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    // "Lo posterior a lo último que vi" no alcanza: lo que otra compu subió tarde (estuvo sin
    // internet, o con el reloj atrasado) lleva fecha vieja y no bajaba nunca. Al abrir, y cada
    // 10 minutos, se compara la lista entera; entre medio, solo lo nuevo.
    private string? PullFrom(string key, DateTime lastFull) =>
        DateTime.UtcNow - lastFull > TimeSpan.FromMinutes(10) ? null : GetState(key);

    // la fecha que viaja es la del envío, no la de la edición: así las demás la ven como nueva
    private static string SentNow() => DateTime.UtcNow.ToString("O");

    // el servidor contestó que ese archivo no: se saltea y siguen los demás. Sin red, sin
    // permiso o con el servidor caído no se saltea nada: se corta y se reintenta entero.
    private static bool IsOnlyThisFile(HttpRequestException ex) =>
        (int?)ex.StatusCode is >= 400 and < 500 and not (401 or 403 or 408 or 429);

    // --- canciones ---

    private async Task PushSongsAsync()
    {
        foreach (var row in songs.ListDirty())
        {
            if (HasConflict(row.Id))
            {
                continue; // esperando decisión del operador; jamás sobrescribir solo
            }
            var remoteSong = new RemoteSong(row.Id, row.Title, row.Lyrics, SentNow(), row.DeletedAt);
            if (row.RemoteUpdatedAt is null)
            {
                songs.MarkSynced(row.Id, await transport.ForceUpsertSongAsync(remoteSong));
                continue;
            }
            var stamp = await transport.UpsertSongAsync(remoteSong, row.RemoteUpdatedAt);
            if (stamp is not null)
            {
                songs.MarkSynced(row.Id, stamp);
            }
            else if (await transport.GetSongAsync(row.Id) is { } remote)
            {
                if (remote.Title == row.Title && remote.Lyrics == row.Lyrics && remote.DeletedAt == row.DeletedAt)
                {
                    songs.MarkSynced(row.Id, remote.UpdatedAt); // las dos compus llegaron a lo mismo
                }
                else
                {
                    RecordConflict(row, remote);
                }
            }
            else
            {
                songs.MarkSynced(row.Id, await transport.ForceUpsertSongAsync(remoteSong));
            }
        }
    }

    private async Task PullSongsAsync()
    {
        var since = PullFrom("songs_since", _lastFullSongs);
        var full = since is null;
        foreach (var remote in await transport.GetSongsSinceAsync(since))
        {
            var local = songs.GetSyncRow(remote.Id);
            if (local is null)
            {
                songs.ApplyRemote(remote.Id, remote.Title, remote.Lyrics, remote.UpdatedAt, remote.DeletedAt);
            }
            else if (local.Dirty)
            {
                if (remote.UpdatedAt != local.RemoteUpdatedAt)
                {
                    RecordConflict(local, remote);
                }
            }
            else if (remote.UpdatedAt != local.RemoteUpdatedAt)
            {
                songs.ApplyRemote(remote.Id, remote.Title, remote.Lyrics, remote.UpdatedAt, remote.DeletedAt);
            }
            since = remote.UpdatedAt;
        }
        SetState("songs_since", since);
        if (full)
        {
            _lastFullSongs = DateTime.UtcNow;
        }
    }

    // --- conflictos ---

    public IReadOnlyList<SongConflict> Conflicts()
    {
        using var command = db.Command(
            """
            SELECT id, local_title, local_lyrics, remote_title, remote_lyrics, remote_updated_at, remote_deleted_at
            FROM sync_conflicts ORDER BY created_at
            """);
        using var reader = command.ExecuteReader();
        var conflicts = new List<SongConflict>();
        while (reader.Read())
        {
            conflicts.Add(new SongConflict(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }
        return conflicts;
    }

    public async Task ResolveConflictAsync(string id, bool keepMine)
    {
        var conflict = Conflicts().FirstOrDefault(c => c.Id == id);
        if (conflict is null)
        {
            return;
        }
        if (keepMine)
        {
            var local = songs.GetSyncRow(id);
            if (local is not null)
            {
                var stamp = await transport.ForceUpsertSongAsync(
                    new RemoteSong(id, local.Title, local.Lyrics, SentNow(), local.DeletedAt));
                songs.MarkSynced(id, stamp);
            }
        }
        else
        {
            songs.ApplyRemote(id, conflict.RemoteTitle, conflict.RemoteLyrics,
                conflict.RemoteUpdatedAt, conflict.RemoteDeletedAt);
        }
        DeleteConflict(id);
        RefreshCounts();
    }

    private bool HasConflict(string id)
    {
        using var command = db.Command("SELECT 1 FROM sync_conflicts WHERE id = $id");
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() is not null;
    }

    private void RecordConflict(SongStore.SongSyncRow local, RemoteSong remote)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                """
                INSERT OR REPLACE INTO sync_conflicts
                    (id, local_title, local_lyrics, remote_title, remote_lyrics, remote_updated_at, remote_deleted_at, created_at)
                VALUES ($id, $lt, $ll, $rt, $rl, $ru, $rd, $now)
                """);
            command.Parameters.AddWithValue("$id", local.Id);
            command.Parameters.AddWithValue("$lt", local.Title);
            command.Parameters.AddWithValue("$ll", local.Lyrics);
            command.Parameters.AddWithValue("$rt", remote.Title);
            command.Parameters.AddWithValue("$rl", remote.Lyrics);
            command.Parameters.AddWithValue("$ru", remote.UpdatedAt);
            command.Parameters.AddWithValue("$rd", (object?)remote.DeletedAt ?? DBNull.Value);
            command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
            command.ExecuteNonQuery();
        }
    }

    private void DeleteConflict(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command("DELETE FROM sync_conflicts WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    // --- medios ---

    private async Task<int> PushMediaAsync()
    {
        var pushed = 0;
        foreach (var record in media.ListDirtyReady())
        {
            var filePath = Path.Combine(mediaDir, record.File!);
            if (!File.Exists(filePath))
            {
                MediaProblem = $"{record.OriginalName}: falta el archivo en esta compu";
                continue;
            }
            // el plan Free rechaza archivos grandes: quedan marcados "solo local"
            // en vez de trabar la cola de subida reintentando para siempre
            if (new FileInfo(filePath).Length > maxUploadBytes)
            {
                media.MarkLocalOnly(record.Id);
                continue;
            }
            try
            {
                await transport.UploadFileAsync("media", record.File!, filePath);
                var thumbnail = Path.Combine(mediaDir, $"{record.Hash}.jpg");
                if (record.Kind == "video" && File.Exists(thumbnail))
                {
                    await transport.UploadFileAsync("media", $"{record.Hash}.jpg", thumbnail);
                }
                await transport.ForceUpsertMediaAsync(new RemoteMedia(
                    record.Id, record.Hash, record.Kind, record.OriginalName, record.File, SentNow(), null));
            }
            catch (HttpRequestException ex) when (IsOnlyThisFile(ex))
            {
                MediaProblem = $"{record.OriginalName}: no se pudo subir ({(int)ex.StatusCode!})";
                continue;
            }
            media.MarkSynced(record.Id);
            pushed++;
        }
        return pushed;
    }

    private async Task PullMediaAsync()
    {
        Directory.CreateDirectory(mediaDir);
        var since = PullFrom("media_since", _lastFullMedia);
        var full = since is null;
        foreach (var remote in await transport.GetMediaSinceAsync(since))
        {
            since = remote.UpdatedAt;
            if (remote.File is null || remote.DeletedAt is not null || media.GetByHash(remote.Hash) is not null)
            {
                continue;
            }
            try
            {
                await transport.DownloadFileAsync("media", remote.File, Path.Combine(mediaDir, remote.File));
            }
            catch (HttpRequestException ex) when (IsOnlyThisFile(ex))
            {
                MediaProblem = $"{remote.OriginalName}: no se pudo bajar ({(int)ex.StatusCode!})";
                continue; // se vuelve a intentar en la próxima comparación entera
            }
            if (remote.Kind == "video")
            {
                try
                {
                    await transport.DownloadFileAsync("media", $"{remote.Hash}.jpg",
                        Path.Combine(mediaDir, $"{remote.Hash}.jpg"));
                }
                catch (HttpRequestException)
                {
                    // sin miniatura remota: no bloquea
                }
            }
            media.ApplyRemote(remote.Id, remote.Hash, remote.Kind, remote.OriginalName, remote.File);
        }
        SetState("media_since", since);
        if (full)
        {
            _lastFullMedia = DateTime.UtcNow;
        }
    }

    // --- carpetas de medios ---

    // Un solo documento en app_settings (sin tabla nueva en Supabase). No se pisa
    // entero: se combina entrada por entrada con lo local y solo se publica si
    // el resultado difiere de lo que hay en la nube.
    private async Task SyncFoldersAsync()
    {
        var remote = ParseFolders(await transport.GetSettingAsync("media_folders"));
        var merged = JsonSerializer.Serialize(media.MergeFolders(remote), JsonSerializerOptions.Web);
        if (merged != JsonSerializer.Serialize(remote, JsonSerializerOptions.Web))
        {
            await transport.SetSettingAsync("media_folders", merged);
        }
    }

    // Borde de confianza: el documento viene de la nube. Ilegible o con entradas
    // incompletas no rompe la sync; lo inválido se descarta y lo local lo reemplaza.
    private static FolderDoc ParseFolders(string? json)
    {
        var doc = new FolderDoc([], []);
        if (json is null)
        {
            return doc;
        }
        try
        {
            var parsed = JsonSerializer.Deserialize<FolderDoc>(json, JsonSerializerOptions.Web);
            foreach (var (id, entry) in parsed?.Folders ?? [])
            {
                if (entry is { Name: not null, UpdatedAt: not null })
                {
                    doc.Folders[id] = entry;
                }
            }
            foreach (var (hash, item) in parsed?.Items ?? [])
            {
                if (item is { UpdatedAt: not null })
                {
                    doc.Items[hash] = item;
                }
            }
        }
        catch (JsonException)
        {
        }
        return doc;
    }

    // Etiquetas de los medios y fondo de cada canción: mismo criterio que las carpetas, cada uno en su documento.
    private Task SyncTagsAsync() =>
        SyncEntriesAsync<TagEntry>("media_tags", media.MergeTags, e => e is { Tags: not null, UpdatedAt: not null });

    private Task SyncSongBackgroundsAsync() =>
        SyncEntriesAsync<SongBackgroundEntry>("song_backgrounds", media.MergeSongBackgrounds, e => e is { Hash: not null, UpdatedAt: not null });

    // En qué días se usó cada fondo. No apura: al abrir y cada 10 minutos.
    private async Task SyncUsesAsync()
    {
        if (DateTime.UtcNow - _lastUses < TimeSpan.FromMinutes(10))
        {
            return;
        }
        await SyncEntriesAsync<SortedSet<string>>("media_uses", media.MergeUses, hashes => hashes.All(h => h is not null));
        _lastUses = DateTime.UtcNow;
    }

    private async Task SyncEntriesAsync<T>(
        string key, Func<SortedDictionary<string, T>, SortedDictionary<string, T>> merge, Func<T, bool> valid) where T : class
    {
        var remote = ParseEntries(await transport.GetSettingAsync(key), valid);
        var merged = JsonSerializer.Serialize(merge(remote), JsonSerializerOptions.Web);
        if (merged != JsonSerializer.Serialize(remote, JsonSerializerOptions.Web))
        {
            await transport.SetSettingAsync(key, merged);
        }
    }

    private static SortedDictionary<string, T> ParseEntries<T>(string? json, Func<T, bool> valid) where T : class
    {
        var entries = new SortedDictionary<string, T>(StringComparer.Ordinal);
        try
        {
            foreach (var (id, entry) in json is null ? [] : JsonSerializer.Deserialize<Dictionary<string, T?>>(json, JsonSerializerOptions.Web) ?? [])
            {
                if (entry is not null && valid(entry))
                {
                    entries[id] = entry;
                }
            }
        }
        catch (JsonException)
        {
        }
        return entries;
    }

    // --- biblias ---

    private async Task SyncBiblesAsync()
    {
        if (bibles is null)
        {
            return;
        }
        var remoteVersions = await transport.GetBibleVersionsAsync();
        var localVersions = bibles.Versions();

        foreach (var local in localVersions.Where(l => remoteVersions.All(r => r.Code != l.Code)))
        {
            var temp = Path.Combine(Path.GetTempPath(), $"renuevo-bible-{local.Code}.xml");
            BibleExporter.Export(db, local.Code, temp);
            await transport.UploadFileAsync("bibles", $"{local.Code}.xml", temp);
            await transport.UpsertBibleVersionAsync(new RemoteBibleVersion(local.Code, local.Name, $"{local.Code}.xml"));
            File.Delete(temp);
        }
        foreach (var remote in remoteVersions.Where(r => localVersions.All(l => l.Code != r.Code)))
        {
            var temp = Path.Combine(Path.GetTempPath(), $"renuevo-bible-{remote.Code}.xml");
            await transport.DownloadFileAsync("bibles", remote.StoragePath, temp);
            BibleImporter.Import(db, temp, remote.Code, remote.Name);
            File.Delete(temp);
        }
    }

    // --- ajustes de pantalla (fuente, tamaño, posición) ---

    private async Task SyncSettingsAsync()
    {
        if (getDisplay is null || applyDisplay is null)
        {
            return;
        }
        var current = JsonSerializer.Serialize(getDisplay(), JsonSerializerOptions.Web);
        // jsonb de Postgres reformatea el JSON y las versiones viejas de la app
        // guardaban otro esquema: se canoniza todo (también lastSynced) para
        // comparar por valor; si no, un texto distinto con el mismo contenido
        // parece "cambio remoto" y pisa el cambio local recién hecho.
        var lastSynced = CanonicalDisplay(GetState("display_synced"));
        var remote = CanonicalDisplay(await transport.GetSettingAsync("display"));

        if (remote is not null && remote != lastSynced && remote != current)
        {
            applyDisplay(JsonSerializer.Deserialize<DisplaySettings>(remote, JsonSerializerOptions.Web)!);
            SetState("display_synced", remote);
        }
        else if (current != lastSynced)
        {
            await transport.SetSettingAsync("display", current);
            SetState("display_synced", current);
        }
    }

    private static string? CanonicalDisplay(string? json)
    {
        if (json is null)
        {
            return null;
        }
        try
        {
            return JsonSerializer.Serialize(
                JsonSerializer.Deserialize<DisplaySettings>(json, JsonSerializerOptions.Web)!, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return json; // ilegible: se compara tal cual y el push lo reemplaza
        }
    }

    // --- estado ---

    private string? GetState(string key)
    {
        using var command = db.Command("SELECT value FROM sync_state WHERE key = $key");
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    private void SetState(string key, string? value)
    {
        if (value is null)
        {
            return;
        }
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "INSERT INTO sync_state (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = $value");
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$value", value);
            command.ExecuteNonQuery();
        }
    }

    private void SetStatus(bool offline, string? lastSync, bool serverMissing = false)
    {
        Status = new SyncStatus(offline, lastSync, songs.CountDirty() + media.CountDirtyReady(),
            Conflicts().Count, _storageBytes, storageLimitBytes, serverMissing);
        StatusChanged?.Invoke(Status);
    }

    private void RefreshCounts() => SetStatus(Status.Offline, Status.LastSync, Status.ServerMissing);

    public void Dispose() => _cts.Cancel();
}
