using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Media;

namespace RenuevoPresenter.Host.Tests.Media;

public class IngestQueueTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), "renuevo-tests", $"{Guid.NewGuid():N}.db");
    private readonly Database _db;
    private readonly MediaStore _store;
    private readonly List<string> _converted = [];

    public IngestQueueTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        _db = new Database(_dbPath);
        _store = new MediaStore(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        File.Delete(_dbPath);
    }

    private IngestQueue Queue(Func<MediaRecord, Task<string>>? convert = null) =>
        new(_store, media =>
        {
            _converted.Add(media.Hash);
            return convert is null ? Task.FromResult($"{media.Hash}.out") : convert(media);
        });

    [Fact]
    public async Task ProcessPending_ConvertsInOrder_AndMarksReady()
    {
        var a = _store.Create("h1", "video", "a.mp4");
        var b = _store.Create("h2", "image", "b.jpg");

        await Queue().ProcessPendingAsync();

        Assert.Equal(["h1", "h2"], _converted);
        Assert.Equal("ready", _store.Get(a.Id)!.Status);
        Assert.Equal("h1.out", _store.Get(a.Id)!.File);
        Assert.Equal("ready", _store.Get(b.Id)!.Status);
    }

    [Fact]
    public async Task MediaDeletedWhileConverting_ItsFilesAreCleanedAndItStaysHidden()
    {
        var media = _store.Create("h1", "video", "a.mp4");
        var cleaned = new List<string>();
        var queue = new IngestQueue(_store, m =>
        {
            _store.Remove(m.Id); // el operador lo eliminó mientras FFmpeg trabajaba
            return Task.FromResult($"{m.Hash}.out");
        }, onRemoved: m => cleaned.Add(m.Hash));

        await queue.ProcessPendingAsync();

        Assert.Equal(["h1"], cleaned); // lo que FFmpeg terminó de escribir no queda suelto
        Assert.Null(_store.Get(media.Id));
    }

    [Fact]
    public async Task ConversionError_MarksErrorAndContinues()
    {
        var bad = _store.Create("malo", "video", "a.mp4");
        var good = _store.Create("bueno", "video", "b.mp4");

        await Queue(media => media.Hash == "malo"
            ? Task.FromException<string>(new InvalidOperationException("codec"))
            : Task.FromResult($"{media.Hash}.out")).ProcessPendingAsync();

        Assert.Equal("error", _store.Get(bad.Id)!.Status);
        Assert.Contains("codec", _store.Get(bad.Id)!.Error);
        Assert.Equal("ready", _store.Get(good.Id)!.Status);
    }

    [Fact]
    public async Task Recover_RequeuesVideoLeftProcessingByClosedApp()
    {
        // la app se cerró a mitad de FFmpeg: la fila quedó 'processing' sin nadie que la termine
        var stuck = _store.Create("colgado", "video", "a.mp4");
        _store.SetProcessing(stuck.Id);
        var queue = Queue();

        queue.RecoverInterrupted();
        await queue.ProcessPendingAsync();

        Assert.Equal(["colgado"], _converted);
        Assert.Equal("ready", _store.Get(stuck.Id)!.Status);
    }
}
