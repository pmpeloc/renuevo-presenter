using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Tests.Data;

public class MediaStoreTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "renuevo-tests", $"{Guid.NewGuid():N}.db");
    private readonly Database _db;

    public MediaStoreTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        _db = new Database(_dbPath);
    }

    public void Dispose()
    {
        _db.Dispose();
        File.Delete(_dbPath);
    }

    private MediaStore Store => new(_db);

    [Fact]
    public void Create_StartsPending()
    {
        var media = Store.Create("hash1", "video", "fondo.mp4");

        Assert.Equal("pending", media.Status);
        Assert.Equal("video", media.Kind);
        Assert.Equal("fondo.mp4", media.OriginalName);
        Assert.Null(media.File);
    }

    [Fact]
    public void GetByHash_FindsExisting()
    {
        Store.Create("hash1", "image", "foto.jpg");

        Assert.NotNull(Store.GetByHash("hash1"));
        Assert.Null(Store.GetByHash("otro"));
    }

    [Fact]
    public void StatusTransitions_Persist()
    {
        var media = Store.Create("hash1", "video", "fondo.mp4");

        Store.SetProcessing(media.Id);
        Assert.Equal("processing", Store.Get(media.Id)!.Status);

        Store.SetReady(media.Id, "hash1.mp4");
        var ready = Store.Get(media.Id)!;
        Assert.Equal("ready", ready.Status);
        Assert.Equal("hash1.mp4", ready.File);

        Store.SetError(media.Id, "boom");
        Assert.Equal("error", Store.Get(media.Id)!.Status);
        Assert.Equal("boom", Store.Get(media.Id)!.Error);
    }

    [Fact]
    public void List_FiltersByKind_NewestFirst()
    {
        Store.Create("h1", "video", "a.mp4");
        Store.Create("h2", "image", "b.jpg");
        Store.Create("h3", "video", "c.mp4");

        var videos = Store.List("video");
        Assert.Equal(2, videos.Count);
        Assert.All(videos, m => Assert.Equal("video", m.Kind));
    }

    [Fact]
    public void NextPending_ReturnsOldestPending()
    {
        var first = Store.Create("h1", "video", "a.mp4");
        Store.Create("h2", "video", "b.mp4");
        Store.SetReady(first.Id, "h1.mp4");

        Assert.Equal("h2", Store.NextPending()!.Hash);
    }

    [Fact]
    public void ApplyRemote_Video_QueuesForCodecCheck_ImageIsReady()
    {
        Store.ApplyRemote("v1", "hv", "video", "fondo.mp4", "hv.mp4");
        Store.ApplyRemote("i1", "hi", "image", "cielo.png", "hi.webp");

        Assert.Equal("pending", Store.GetByHash("hv")!.Status);
        Assert.Equal("hv.mp4", Store.GetByHash("hv")!.File);
        Assert.Equal("ready", Store.GetByHash("hi")!.Status);
    }

    // --- eliminar solo en esta computadora ---

    [Fact]
    public void Remove_HidesMedia_ButKeepsHashKnownSoSyncDoesNotBringItBack()
    {
        var media = Store.Create("h1", "video", "a.mp4");
        Store.SetReady(media.Id, "h1.mp4");

        Store.Remove(media.Id);

        Assert.Empty(Store.List("video"));
        Assert.Null(Store.Get(media.Id));
        Assert.True(Store.GetByHash("h1")!.Removed);
    }

    [Fact]
    public void Remove_TakesMediaOutOfQueues()
    {
        var pending = Store.Create("h1", "video", "a.mp4");
        var ready = Store.Create("h2", "video", "b.mp4");
        Store.SetReady(ready.Id, "h2.mp4");

        Store.Remove(pending.Id);
        Store.Remove(ready.Id);

        Assert.Null(Store.NextPending());
        Assert.Empty(Store.ListDirtyReady());
        Assert.Equal(0, Store.CountDirtyReady());
    }

    [Fact]
    public void Revive_BringsRemovedMediaBackAsPending()
    {
        var media = Store.Create("h1", "image", "a.png");
        Store.SetReady(media.Id, "h1.webp");
        Store.Remove(media.Id);

        Store.Revive(media.Id);

        var revived = Assert.Single(Store.List("image"));
        Assert.Equal(media.Id, revived.Id);
        Assert.Equal("pending", revived.Status);
        Assert.False(revived.Removed);
    }

    // --- carpetas ---

    [Fact]
    public void Folders_CreateRenameReorderDelete()
    {
        var a = Store.CreateFolder("Alabanza");
        var b = Store.CreateFolder("Navidad");
        var c = Store.CreateFolder("Jóvenes");
        Assert.Equal(["Alabanza", "Navidad", "Jóvenes"], Store.ListFolders().Select(f => f.Name));

        Store.RenameFolder(b.Id, "Navidad 2026");
        Store.ReorderFolders([c.Id, a.Id, b.Id]);
        Assert.Equal(["Jóvenes", "Alabanza", "Navidad 2026"], Store.ListFolders().Select(f => f.Name));

        Store.DeleteFolder(a.Id);
        Assert.Equal(["Jóvenes", "Navidad 2026"], Store.ListFolders().Select(f => f.Name));
    }

    [Fact]
    public void SetFolder_ShowsInList_AndDeletingTheFolderFreesTheMedia()
    {
        var folder = Store.CreateFolder("Fondos");
        var media = Store.Create("h1", "video", "a.mp4");

        Store.SetFolder(media.Id, folder.Id);
        Assert.Equal(folder.Id, Store.List("video")[0].FolderId);

        Store.SetFolder(media.Id, null);
        Assert.Null(Store.List("video")[0].FolderId);

        Store.SetFolder(media.Id, folder.Id);
        Store.DeleteFolder(folder.Id);
        Assert.Null(Store.List("video")[0].FolderId); // el medio no se borra: queda sin carpeta
    }

    [Fact]
    public void MergeFolders_NewerEntryWins_OlderIsIgnored_UnknownHashesAreKept()
    {
        var folder = Store.CreateFolder("Local");
        var media = Store.Create("h1", "video", "a.mp4");
        Store.SetFolder(media.Id, folder.Id);

        var merged = Store.MergeFolders(new FolderDoc(
            new()
            {
                [folder.Id] = new FolderEntry("Viejo remoto", 5, "2000-01-01T00:00:00.0000000Z", false),
                ["remota"] = new FolderEntry("Remota", 1, "2026-01-01T00:00:00.0000000Z", false),
            },
            new()
            {
                ["h1"] = new FolderItem("remota", "9999-01-01T00:00:00.0000000Z"),
                ["hash-de-otra-compu"] = new FolderItem("remota", "2026-01-01T00:00:00.0000000Z"),
            }));

        Assert.Equal(["Local", "Remota"], Store.ListFolders().Select(f => f.Name)); // el remoto viejo no pisa
        Assert.Equal("remota", Store.List("video")[0].FolderId); // el remoto más nuevo gana
        // lo de un medio que esta compu no tiene se conserva para no borrarlo de la nube
        Assert.Equal("remota", merged.Items["hash-de-otra-compu"].FolderId);
        Assert.Equal("Local", merged.Folders[folder.Id].Name);
    }

    [Fact]
    public void RecordUse_Counts_WithoutTouchingTheRestNorNotifying()
    {
        var store = Store;
        var media = store.Create("h1", "video", "a.mp4");
        var notified = 0;
        store.Changed += _ => notified++;

        store.RecordUse(media.Hash, new DateOnly(2026, 12, 20));
        store.RecordUse(media.Hash, new DateOnly(2026, 12, 20)); // la misma reunión cuenta una vez
        store.RecordUse(media.Hash, new DateOnly(2026, 12, 27));

        var after = store.Get(media.Id)!;
        Assert.Equal(2, after.Uses);
        Assert.Equal(media.UpdatedAt, after.UpdatedAt);
        Assert.Equal(0, notified); // la lista no se reacomoda bajo el mouse justo al tocar un fondo
    }

    [Fact]
    public void CreatedAt_DoesNotMoveWhenTheMediaChanges()
    {
        var media = Store.Create("h1", "video", "a.mp4");
        var created = Store.Get(media.Id)!.CreatedAt;
        Assert.NotEmpty(created);

        Store.SetReady(media.Id, "h1.mp4");
        Assert.Equal(created, Store.Get(media.Id)!.CreatedAt);

        Store.ApplyRemote("r1", "h2", "video", "b.mp4", "h2.mp4");
        Assert.NotEmpty(Store.Get("r1")!.CreatedAt);
    }

    [Fact]
    public void CreatedAt_OfALibraryFromAnEarlierVersion_TakesTheDateItHad()
    {
        var media = Store.Create("h1", "video", "a.mp4");
        using (var old = _db.Command("ALTER TABLE media DROP COLUMN created_at"))
        {
            old.ExecuteNonQuery();
        }
        using var upgraded = new Database(_dbPath);

        Assert.Equal(media.UpdatedAt, new MediaStore(upgraded).Get(media.Id)!.CreatedAt);
    }

    [Fact]
    public void SetTags_CleansDuplicatesAndBlanks_AndCanBeEmptied()
    {
        var media = Store.Create("h1", "video", "a.mp4");
        Assert.Equal("", Store.Get(media.Id)!.Tags);

        Store.SetTags(media.Id, [" rápido ", "Rápido", "", "con,coma", "lento"]);
        Assert.Equal("rápido,con coma,lento", Store.Get(media.Id)!.Tags);

        Store.SetTags(media.Id, []);
        Assert.Equal("", Store.Get(media.Id)!.Tags);
    }

    [Fact]
    public void MergeTags_NewerEntryWins_AndUnknownHashesAreKept()
    {
        var a = Store.Create("h1", "video", "a.mp4");
        var b = Store.Create("h2", "video", "b.mp4");
        Store.SetTags(a.Id, ["local"]);
        Store.SetTags(b.Id, ["local"]);

        var merged = Store.MergeTags(new()
        {
            ["h1"] = new TagEntry("viejo", "2000-01-01T00:00:00.0000000Z"),
            ["h2"] = new TagEntry("nuevo", "9999-01-01T00:00:00.0000000Z"),
            ["otra"] = new TagEntry("lento", "2026-01-01T00:00:00.0000000Z"),
        });

        Assert.Equal("local", Store.Get(a.Id)!.Tags);
        Assert.Equal("nuevo", Store.Get(b.Id)!.Tags);
        Assert.Equal("lento", merged["otra"].Tags);
    }
}
