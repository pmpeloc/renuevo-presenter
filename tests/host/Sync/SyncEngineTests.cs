using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Sync;

namespace RenuevoPresenter.Host.Tests.Sync;

/// <summary>Transporte en memoria que simula Supabase (canciones).</summary>
public sealed class FakeTransport : ISyncTransport
{
    public readonly Dictionary<string, RemoteSong> Songs = [];
    public readonly Dictionary<string, RemoteMedia> Media = [];
    public readonly Dictionary<string, string> Uploads = []; // "bucket/path" -> archivo local
    public readonly Dictionary<string, string> Settings = [];
    public readonly List<RemoteBibleVersion> BibleVersions = [];
    public bool Offline;
    public bool ServerMissing;
    public string? Rejects; // archivo que el servidor no acepta (400)
    public RemoteMedia? LastPushed; // tal como lo mandó el motor, con su fecha
    public long StorageBytes;
    private int _clock = 1000;

    public string Tick() => $"2026-08-23T00:00:00.{_clock++:D4}+00:00";

    public Task<bool> IsServerMissingAsync() => Task.FromResult(ServerMissing);

    private void ThrowIfOffline()
    {
        if (Offline)
        {
            throw new HttpRequestException("offline");
        }
    }

    public Task<IReadOnlyList<RemoteSong>> GetSongsSinceAsync(string? sinceIso)
    {
        ThrowIfOffline();
        var results = Songs.Values
            .Where(s => sinceIso is null || string.CompareOrdinal(s.UpdatedAt, sinceIso) > 0)
            .OrderBy(s => s.UpdatedAt, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult<IReadOnlyList<RemoteSong>>(results);
    }

    public Task<RemoteSong?> GetSongAsync(string id)
    {
        ThrowIfOffline();
        return Task.FromResult(Songs.GetValueOrDefault(id));
    }

    public Task<string?> UpsertSongAsync(RemoteSong song, string? baseUpdatedAt)
    {
        ThrowIfOffline();
        var current = Songs.GetValueOrDefault(song.Id);
        if (current?.UpdatedAt != baseUpdatedAt)
        {
            return Task.FromResult<string?>(null);
        }
        var stamp = Tick();
        Songs[song.Id] = song with { UpdatedAt = stamp };
        return Task.FromResult<string?>(stamp);
    }

    public Task<string> ForceUpsertSongAsync(RemoteSong song)
    {
        ThrowIfOffline();
        var stamp = Tick();
        Songs[song.Id] = song with { UpdatedAt = stamp };
        return Task.FromResult(stamp);
    }

    public Task<IReadOnlyList<RemoteMedia>> GetMediaSinceAsync(string? sinceIso)
    {
        ThrowIfOffline();
        var results = Media.Values
            .Where(m => sinceIso is null || string.CompareOrdinal(m.UpdatedAt, sinceIso) > 0)
            .OrderBy(m => m.UpdatedAt, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult<IReadOnlyList<RemoteMedia>>(results);
    }

    public Task<string> ForceUpsertMediaAsync(RemoteMedia media)
    {
        ThrowIfOffline();
        LastPushed = media;
        var stamp = Tick();
        Media[media.Id] = media with { UpdatedAt = stamp };
        return Task.FromResult(stamp);
    }

    public Task UploadFileAsync(string bucket, string path, string localFile)
    {
        ThrowIfOffline();
        if (path == Rejects)
        {
            throw new HttpRequestException("rechazado", null, System.Net.HttpStatusCode.BadRequest);
        }
        Uploads[$"{bucket}/{path}"] = localFile;
        return Task.CompletedTask;
    }

    public Task DownloadFileAsync(string bucket, string path, string localFile)
    {
        ThrowIfOffline();
        if (!Uploads.ContainsKey($"{bucket}/{path}"))
        {
            throw new HttpRequestException("404", null, System.Net.HttpStatusCode.NotFound);
        }
        File.WriteAllText(localFile, $"contenido {path}");
        return Task.CompletedTask;
    }

    public Task<long> GetStorageBytesAsync()
    {
        ThrowIfOffline();
        return Task.FromResult(StorageBytes);
    }

    public Task<IReadOnlyList<RemoteBibleVersion>> GetBibleVersionsAsync()
    {
        ThrowIfOffline();
        return Task.FromResult<IReadOnlyList<RemoteBibleVersion>>(BibleVersions.ToList());
    }

    public Task UpsertBibleVersionAsync(RemoteBibleVersion version)
    {
        ThrowIfOffline();
        BibleVersions.RemoveAll(v => v.Code == version.Code);
        BibleVersions.Add(version);
        return Task.CompletedTask;
    }

    public Task<string?> GetSettingAsync(string key)
    {
        ThrowIfOffline();
        return Task.FromResult(Settings.GetValueOrDefault(key));
    }

    public int SettingWrites;

    public Task SetSettingAsync(string key, string json)
    {
        ThrowIfOffline();
        SettingWrites++;
        Settings[key] = json;
        return Task.CompletedTask;
    }
}

public class SyncEngineTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
    private readonly Database _db;
    private readonly SongStore _songs;
    private readonly MediaStore _media;
    private readonly FakeTransport _remote = new();
    private readonly SyncEngine _engine;

    public SyncEngineTests()
    {
        Directory.CreateDirectory(_root);
        _db = new Database(Path.Combine(_root, "test.db"));
        _songs = new SongStore(_db);
        _media = new MediaStore(_db);
        _engine = new SyncEngine(_db, _songs, _media, _remote, Path.Combine(_root, "media"));
    }

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task DisplaySetting_ReformattedRemoteJson_DoesNotStompLocalChange()
    {
        // jsonb de Postgres devuelve el mismo JSON con otro formato (espacios,
        // orden): eso no debe contar como "cambio remoto" ni pisar lo local.
        var display = DisplaySettings.Default;
        using var engine = MakeDisplayEngine(() => display, d => display = d);
        await engine.SyncOnceAsync(); // publica el estado inicial

        // el remoto guarda lo mismo pero reformateado, como hace jsonb
        _remote.Settings["display"] =
            "{\"position\": \"middle\", \"blackBox\": true, \"fontFamily\": \"Outfit\", \"sizeVh\": 10, \"uppercase\": false}";

        display = display with { Uppercase = true }; // el operador tilda el check
        await engine.SyncOnceAsync();

        Assert.True(display.Uppercase); // no se destildó
        await engine.SyncOnceAsync();
        Assert.True(display.Uppercase); // y sigue así en ciclos posteriores
        Assert.Contains("\"uppercase\":true", _remote.Settings["display"]);
    }

    private SyncEngine MakeDisplayEngine(
        Func<DisplaySettings> get, Action<DisplaySettings> apply) =>
        new(_db, _songs, _media, _remote, Path.Combine(_root, "media"), getDisplay: get, applyDisplay: apply);

    [Fact]
    public async Task LocalCreate_IsPushed()
    {
        var song = _songs.Create("Nueva", "letra");

        await _engine.SyncOnceAsync();

        Assert.Equal("Nueva", _remote.Songs[song.Id].Title);
        Assert.Empty(_engine.Conflicts());
        // sin cambios pendientes: otro sync no re-empuja
        var stamp = _remote.Songs[song.Id].UpdatedAt;
        await _engine.SyncOnceAsync();
        Assert.Equal(stamp, _remote.Songs[song.Id].UpdatedAt);
    }

    [Fact]
    public async Task RemoteCreate_IsPulled()
    {
        _remote.Songs["abc"] = new RemoteSong("abc", "Remota", "letra remota", _remote.Tick(), null);

        await _engine.SyncOnceAsync();

        var local = _songs.Get("abc");
        Assert.NotNull(local);
        Assert.Equal("Remota", local.Title);
    }

    [Fact]
    public async Task LocalEdit_AfterSync_PushesWithoutConflict()
    {
        var song = _songs.Create("Original", "v1");
        await _engine.SyncOnceAsync();

        _songs.Update(song.Id, "Editada", "v2");
        await _engine.SyncOnceAsync();

        Assert.Equal("Editada", _remote.Songs[song.Id].Title);
        Assert.Empty(_engine.Conflicts());
    }

    [Fact]
    public async Task RemoteEdit_IsApplied_WhenLocalIsClean()
    {
        var song = _songs.Create("Original", "v1");
        await _engine.SyncOnceAsync();

        _remote.Songs[song.Id] = _remote.Songs[song.Id] with { Lyrics = "editada afuera", UpdatedAt = _remote.Tick() };
        await _engine.SyncOnceAsync();

        Assert.Equal("editada afuera", _songs.Get(song.Id)!.Lyrics);
    }

    [Fact]
    public async Task ConcurrentEdit_ProducesConflict_AndKeepsBothVersions()
    {
        var song = _songs.Create("Original", "v1");
        await _engine.SyncOnceAsync();

        _remote.Songs[song.Id] = _remote.Songs[song.Id] with { Lyrics = "cambio remoto", UpdatedAt = _remote.Tick() };
        _songs.Update(song.Id, "Original", "cambio local");
        await _engine.SyncOnceAsync();

        var conflict = Assert.Single(_engine.Conflicts());
        Assert.Equal("cambio local", conflict.LocalLyrics);
        Assert.Equal("cambio remoto", conflict.RemoteLyrics);
        // nada se sobrescribió en silencio
        Assert.Equal("cambio remoto", _remote.Songs[song.Id].Lyrics);
        Assert.Equal("cambio local", _songs.Get(song.Id)!.Lyrics);
    }

    [Fact]
    public async Task ResolveMine_ForcesLocalToRemote()
    {
        var song = await MakeConflict();

        await _engine.ResolveConflictAsync(song, keepMine: true);
        await _engine.SyncOnceAsync();

        Assert.Equal("cambio local", _remote.Songs[song].Lyrics);
        Assert.Empty(_engine.Conflicts());
    }

    [Fact]
    public async Task ResolveTheirs_AppliesRemoteLocally()
    {
        var song = await MakeConflict();

        await _engine.ResolveConflictAsync(song, keepMine: false);

        Assert.Equal("cambio remoto", _songs.Get(song)!.Lyrics);
        Assert.Empty(_engine.Conflicts());
        // y no queda nada pendiente que re-empuje lo viejo
        await _engine.SyncOnceAsync();
        Assert.Equal("cambio remoto", _remote.Songs[song].Lyrics);
    }

    [Fact]
    public async Task SongCreatedWithAKnownId_NeverStompsTheSharedOne()
    {
        _remote.Songs["igual"] = new RemoteSong("igual", "Uno", "letra", _remote.Tick(), null);
        _remote.Songs["editada"] = new RemoteSong("editada", "Dos", "corregida por otro", _remote.Tick(), null);
        _songs.CreateWithId("igual", "Uno", "letra");
        _songs.CreateWithId("editada", "Dos", "original");
        _songs.CreateWithId("nueva", "Tres", "c");

        await _engine.SyncOnceAsync();

        Assert.Equal("corregida por otro", _remote.Songs["editada"].Lyrics);
        Assert.Equal("editada", Assert.Single(_engine.Conflicts()).Id);
        Assert.Equal("c", _remote.Songs["nueva"].Lyrics);
        Assert.False(_songs.GetSyncRow("igual")!.Dirty);
        Assert.True(_engine.SongsPulled);
    }

    [Fact]
    public async Task Offline_KeepsPendingChanges_AndRecovers()
    {
        var song = _songs.Create("Sin red", "letra");
        _remote.Offline = true;

        await _engine.SyncOnceAsync();
        Assert.True(_engine.Status.Offline);
        Assert.Empty(_remote.Songs);

        _remote.Offline = false;
        await _engine.SyncOnceAsync();
        Assert.False(_engine.Status.Offline);
        Assert.Equal("Sin red", _remote.Songs[song.Id].Title);
    }

    [Fact]
    public async Task ServerMissing_IsReported_SoTheOperatorKnowsSupabaseIsPaused()
    {
        _songs.Create("Nueva", "letra");
        _remote.Offline = true;
        _remote.ServerMissing = true;

        await _engine.SyncOnceAsync();
        Assert.True(_engine.Status.Offline);
        Assert.True(_engine.Status.ServerMissing);
        Assert.Equal(1, _engine.Status.Pending);

        _remote.Offline = false;
        _remote.ServerMissing = false;
        await _engine.SyncOnceAsync();
        Assert.False(_engine.Status.ServerMissing);
    }

    [Fact]
    public async Task LocalDelete_PropagatesAsSoftDelete()
    {
        var song = _songs.Create("Borrable", "x");
        await _engine.SyncOnceAsync();

        _songs.Delete(song.Id);
        await _engine.SyncOnceAsync();

        Assert.NotNull(_remote.Songs[song.Id].DeletedAt);
    }

    [Fact]
    public async Task RemoteDelete_HidesLocally()
    {
        var song = _songs.Create("Borrada afuera", "x");
        await _engine.SyncOnceAsync();

        _remote.Songs[song.Id] = _remote.Songs[song.Id] with { DeletedAt = "2026-08-23T00:00:00+00:00", UpdatedAt = _remote.Tick() };
        await _engine.SyncOnceAsync();

        Assert.Null(_songs.Get(song.Id));
    }

    [Fact]
    public async Task StorageUsage_IsReportedInStatus()
    {
        _remote.StorageBytes = 850_000_000;

        await _engine.SyncOnceAsync();

        Assert.Equal(850_000_000, _engine.Status.StorageBytes);
        Assert.Equal(1_000_000_000, _engine.Status.StorageLimitBytes);
    }

    [Fact]
    public async Task ReadyMedia_IsUploadedWithMetadata()
    {
        Directory.CreateDirectory(Path.Combine(_root, "media"));
        await File.WriteAllTextAsync(Path.Combine(_root, "media", "hash1.webp"), "img");
        var media = _media.Create("hash1", "image", "foto.png");
        _media.SetReady(media.Id, "hash1.webp");

        await _engine.SyncOnceAsync();

        Assert.Equal("hash1", _remote.Media[media.Id].Hash);
        Assert.True(_remote.Uploads.ContainsKey("media/hash1.webp"));
        // segundo sync no re-sube
        _remote.Uploads.Clear();
        await _engine.SyncOnceAsync();
        Assert.Empty(_remote.Uploads);
    }

    [Fact]
    public async Task OversizedMedia_IsMarkedLocalOnly_AndDoesNotBlockTheQueue()
    {
        Directory.CreateDirectory(Path.Combine(_root, "media"));
        // motor de test con límite de subida diminuto (10 bytes)
        var engine = new SyncEngine(_db, _songs, _media, _remote, Path.Combine(_root, "media"),
            maxUploadBytes: 10);
        await File.WriteAllTextAsync(Path.Combine(_root, "media", "grande.mp4"), "mucho más de diez bytes de contenido");
        await File.WriteAllTextAsync(Path.Combine(_root, "media", "chico.webp"), "ok");
        var big = _media.Create("hbig", "video", "grande.mp4");
        _media.SetReady(big.Id, "grande.mp4");
        var small = _media.Create("hsmall", "image", "chico.png");
        _media.SetReady(small.Id, "chico.webp");

        await engine.SyncOnceAsync();

        Assert.True(_media.Get(big.Id)!.LocalOnly);
        Assert.False(_remote.Media.ContainsKey(big.Id));
        // el chico pasó igual: el grande no traba la cola
        Assert.True(_remote.Media.ContainsKey(small.Id));
        Assert.False(engine.Status.Offline);
        Assert.Equal(0, engine.Status.Pending);
    }

    [Fact]
    public async Task RemoteMedia_IsDownloadedToCache()
    {
        _remote.Uploads["media/hx.webp"] = "origen";
        _remote.Media["m1"] = new RemoteMedia("m1", "hx", "image", "cielo.png", "hx.webp", _remote.Tick(), null);

        await _engine.SyncOnceAsync();

        var local = _media.GetByHash("hx");
        Assert.NotNull(local);
        Assert.Equal("ready", local.Status);
        Assert.True(File.Exists(Path.Combine(_root, "media", "hx.webp")));
    }

    // Reporte del dueño (2026-12-26): 8 imágenes de octubre que otra compu subió recién en diciembre
    // nunca bajaron: llevaban fecha vieja y se pedía solo "lo posterior a lo último que vi".
    [Fact]
    public async Task MediaUploadedLate_WithAnOldDate_StillArrives()
    {
        _remote.Uploads["media/nuevo.webp"] = "origen";
        _remote.Media["m2"] = new RemoteMedia("m2", "h-nuevo", "image", "nuevo.png", "nuevo.webp", "2026-12-17T00:00:00+00:00", null);
        await _engine.SyncOnceAsync();

        _remote.Uploads["media/viejo.webp"] = "origen";
        _remote.Media["m1"] = new RemoteMedia("m1", "h-viejo", "image", "viejo.png", "viejo.webp", "2026-10-11T00:00:00+00:00", null);
        using var reopened = new SyncEngine(_db, _songs, _media, _remote, Path.Combine(_root, "media"));
        await reopened.SyncOnceAsync();

        Assert.NotNull(_media.GetByHash("h-viejo"));
    }

    [Fact]
    public async Task Upload_CarriesTheMomentItWasSent_NotWhenItWasAdded()
    {
        Directory.CreateDirectory(Path.Combine(_root, "media"));
        await File.WriteAllTextAsync(Path.Combine(_root, "media", "a.webp"), "img");
        var media = _media.Create("ha", "image", "a.png");
        _media.SetReady(media.Id, "a.webp");
        await Task.Delay(30);
        var before = DateTime.UtcNow.ToString("O");

        await _engine.SyncOnceAsync();

        Assert.True(string.CompareOrdinal(_remote.LastPushed!.UpdatedAt, before) >= 0);
    }

    [Fact]
    public async Task OneBadFile_DoesNotStopTheOthers_GoingUpOrComingDown()
    {
        Directory.CreateDirectory(Path.Combine(_root, "media"));
        await File.WriteAllTextAsync(Path.Combine(_root, "media", "malo.webp"), "x");
        await File.WriteAllTextAsync(Path.Combine(_root, "media", "bueno.webp"), "x");
        _media.SetReady(_media.Create("h0", "image", "sin archivo.png").Id, "no-existe.webp");
        _media.SetReady(_media.Create("h1", "image", "malo.png").Id, "malo.webp");
        var good = _media.Create("h2", "image", "bueno.png");
        _media.SetReady(good.Id, "bueno.webp");
        _remote.Rejects = "malo.webp";
        _remote.Media["r1"] = new RemoteMedia("r1", "hr1", "image", "perdido.png", "perdido.webp", "2026-08-23T00:00:00.0001+00:00", null);
        _remote.Media["r2"] = new RemoteMedia("r2", "hr2", "image", "sano.png", "sano.webp", "2026-08-23T00:00:00.0002+00:00", null);
        _remote.Uploads["media/sano.webp"] = "origen";

        await _engine.SyncOnceAsync();

        Assert.True(_remote.Media.ContainsKey(good.Id));
        Assert.NotNull(_media.GetByHash("hr2"));
        Assert.Null(_media.GetByHash("hr1"));
        Assert.False(_engine.Status.Offline);
        Assert.Contains("perdido.png", _engine.MediaProblem); // queda anotado para el monitor
    }

    [Fact]
    public async Task RemovedMedia_IsNotDownloadedAgain_EvenIfTheRemoteRowChanges()
    {
        _remote.Uploads["media/hx.webp"] = "origen";
        _remote.Media["m1"] = new RemoteMedia("m1", "hx", "image", "cielo.png", "hx.webp", _remote.Tick(), null);
        await _engine.SyncOnceAsync();

        // el operador lo elimina solo en esta compu
        _media.Remove(_media.GetByHash("hx")!.Id);
        File.Delete(Path.Combine(_root, "media", "hx.webp"));
        _remote.Media["m1"] = _remote.Media["m1"] with { UpdatedAt = _remote.Tick() };
        await _engine.SyncOnceAsync();

        Assert.Empty(_media.List("image"));
        Assert.False(File.Exists(Path.Combine(_root, "media", "hx.webp")));
        // y en la nube sigue intacto para la otra compu
        Assert.Null(_remote.Media["m1"].DeletedAt);
    }

    [Fact]
    public async Task Folders_SyncBetweenTwoComputers_AndMergeConcurrentChanges()
    {
        using var otherDb = new Database(Path.Combine(_root, "other.db"));
        var otherMedia = new MediaStore(otherDb);
        using var other = new SyncEngine(otherDb, new SongStore(otherDb), otherMedia, _remote, Path.Combine(_root, "media-other"));

        var folder = _media.CreateFolder("Navidad");
        var media = _media.Create("h1", "video", "a.mp4");
        _media.SetFolder(media.Id, folder.Id);
        await _engine.SyncOnceAsync();
        await other.SyncOnceAsync();
        Assert.Equal("Navidad", Assert.Single(otherMedia.ListFolders()).Name);

        // cambios en las dos compus antes de sincronizar: ninguno se pierde
        _media.CreateFolder("Jóvenes");
        otherMedia.RenameFolder(folder.Id, "Navidad 2026");
        await _engine.SyncOnceAsync();
        await other.SyncOnceAsync();
        await _engine.SyncOnceAsync();

        Assert.Equal(["Navidad 2026", "Jóvenes"], _media.ListFolders().Select(f => f.Name));
        Assert.Equal(["Navidad 2026", "Jóvenes"], otherMedia.ListFolders().Select(f => f.Name));
        // la asignación del video viaja por hash aunque la otra compu aún no lo tenga
        otherMedia.ApplyRemote(media.Id, "h1", "video", "a.mp4", "h1.mp4");
        Assert.Equal(folder.Id, otherMedia.List("video")[0].FolderId);
    }

    [Fact]
    public async Task Folders_WithoutChanges_AreNotRewrittenEveryCycle()
    {
        await _engine.SyncOnceAsync();
        Assert.False(_remote.Settings.ContainsKey("media_folders")); // nada que publicar

        _media.CreateFolder("Fondos");
        await _engine.SyncOnceAsync();
        var writes = _remote.SettingWrites;
        // jsonb reformatea el documento: no debe contar como cambio
        _remote.Settings["media_folders"] = _remote.Settings["media_folders"].Replace("{", "{ ").Replace("}", " }");
        await _engine.SyncOnceAsync();

        Assert.Equal(writes, _remote.SettingWrites);
    }

    [Fact]
    public async Task Folders_UnreadableRemoteDocument_IsReplacedInsteadOfBreakingSync()
    {
        _remote.Settings["media_folders"] = "{\"folders\": {\"x\": null}, \"items\": 7}";
        _media.CreateFolder("Fondos");

        await _engine.SyncOnceAsync();

        Assert.False(_engine.Status.Offline);
        Assert.Contains("Fondos", _remote.Settings["media_folders"]);
    }

    private async Task<string> MakeConflict()
    {
        var song = _songs.Create("Original", "v1");
        await _engine.SyncOnceAsync();
        _remote.Songs[song.Id] = _remote.Songs[song.Id] with { Lyrics = "cambio remoto", UpdatedAt = _remote.Tick() };
        _songs.Update(song.Id, "Original", "cambio local");
        await _engine.SyncOnceAsync();
        Assert.Single(_engine.Conflicts());
        return song.Id;
    }

    [Fact]
    public async Task Tags_SyncBetweenTwoComputers_WithoutRewritingEveryCycle()
    {
        using var otherDb = new Database(Path.Combine(_root, "other-tags.db"));
        var otherMedia = new MediaStore(otherDb);
        using var other = new SyncEngine(otherDb, new SongStore(otherDb), otherMedia, _remote, Path.Combine(_root, "media-other-tags"));
        await _engine.SyncOnceAsync();
        Assert.False(_remote.Settings.ContainsKey("media_tags")); // nada que publicar

        var media = _media.Create("h1", "video", "a.mp4");
        _media.SetTags(media.Id, ["rápido"]);
        await _engine.SyncOnceAsync();
        await other.SyncOnceAsync();
        otherMedia.ApplyRemote(media.Id, "h1", "video", "a.mp4", "h1.mp4");
        Assert.Equal("rápido", otherMedia.List("video")[0].Tags);

        var writes = _remote.SettingWrites;
        await _engine.SyncOnceAsync();
        await other.SyncOnceAsync();
        Assert.Equal(writes, _remote.SettingWrites);
    }

    [Fact]
    public async Task Uses_FromEveryComputer_AddUp_WithoutRewriting()
    {
        using var otherDb = new Database(Path.Combine(_root, "other-uses.db"));
        var otherMedia = new MediaStore(otherDb);
        using var other = new SyncEngine(otherDb, new SongStore(otherDb), otherMedia, _remote, Path.Combine(_root, "media-other-uses"));
        const string hash = "0123456789abcdef0123";
        _media.Create(hash, "video", "a.mp4");
        _media.RecordUse(hash, new DateOnly(2026, 12, 20));
        otherMedia.RecordUse(hash, new DateOnly(2026, 12, 20));
        otherMedia.RecordUse(hash, new DateOnly(2026, 12, 27));

        await other.SyncOnceAsync();
        await _engine.SyncOnceAsync();
        Assert.Equal(2, _media.GetByHash(hash)!.Uses);

        var writes = _remote.SettingWrites;
        _engine.PullEverything();
        other.PullEverything();
        await _engine.SyncOnceAsync();
        await other.SyncOnceAsync();
        Assert.Equal(writes, _remote.SettingWrites);
    }

    [Fact]
    public async Task SongBackgrounds_SyncBetweenTwoComputers_AndRemovingAlsoTravels()
    {
        using var otherDb = new Database(Path.Combine(_root, "other-bg.db"));
        var otherMedia = new MediaStore(otherDb);
        using var other = new SyncEngine(otherDb, new SongStore(otherDb), otherMedia, _remote, Path.Combine(_root, "media-other-bg"));

        _media.SetSongBackground("s1", "h1");
        await _engine.SyncOnceAsync();
        await other.SyncOnceAsync();
        Assert.Equal("h1", otherMedia.SongBackground("s1"));

        await Task.Delay(20);
        otherMedia.SetSongBackground("s1", null);
        await other.SyncOnceAsync();
        await _engine.SyncOnceAsync();
        Assert.Null(_media.SongBackground("s1"));

        var writes = _remote.SettingWrites;
        await _engine.SyncOnceAsync();
        await other.SyncOnceAsync();
        Assert.Equal(writes, _remote.SettingWrites);
    }

    [Theory]
    [InlineData("7")]
    [InlineData("{\"h1\": null, \"h2\": {\"tags\": null, \"updatedAt\": \"9999\"}}")]
    public async Task Tags_UnreadableRemoteDocument_DoesNotBreakSync(string broken)
    {
        _remote.Settings["media_tags"] = broken;
        var media = _media.Create("h1", "video", "a.mp4");
        _media.SetTags(media.Id, ["lento"]);

        await _engine.SyncOnceAsync();

        Assert.False(_engine.Status.Offline);
        Assert.Contains("lento", System.Text.RegularExpressions.Regex.Unescape(_remote.Settings["media_tags"]));
    }
}
