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
}
