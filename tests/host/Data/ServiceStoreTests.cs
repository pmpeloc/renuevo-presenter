using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Tests.Data;

public class ServiceStoreTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "renuevo-tests", $"{Guid.NewGuid():N}.db");
    private readonly Database _db;

    public ServiceStoreTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        _db = new Database(_dbPath);
    }

    public void Dispose()
    {
        _db.Dispose();
        File.Delete(_dbPath);
    }

    private ServiceStore Store => new(_db);

    [Fact]
    public void Add_AppendsInOrder()
    {
        Store.Add("song", "id-1", "Primera");
        Store.Add("song", "id-2", "Segunda");

        var items = Store.List();
        Assert.Equal(["Primera", "Segunda"], items.Select(i => i.Title).ToArray());
    }

    [Fact]
    public void Remove_DeletesSingleItem()
    {
        var first = Store.Add("song", "id-1", "Primera");
        Store.Add("song", "id-2", "Segunda");

        Store.Remove(first.Id);

        Assert.Equal("Segunda", Assert.Single(Store.List()).Title);
    }

    [Fact]
    public void Clear_EmptiesTheService()
    {
        Store.Add("song", "id-1", "Primera");
        Store.Add("pptx", null, "Anuncios.pptx");

        Store.Clear();

        Assert.Empty(Store.List());
    }

    [Fact]
    public void Reorder_AppliesGivenOrder()
    {
        var a = Store.Add("song", "id-1", "A");
        var b = Store.Add("song", "id-2", "B");
        var c = Store.Add("song", "id-3", "C");

        Store.Reorder([c.Id, a.Id, b.Id]);

        Assert.Equal(["C", "A", "B"], Store.List().Select(i => i.Title).ToArray());
    }
}
