using System.Net;
using System.Net.Sockets;
using RenuevoPresenter.Host.Update;

namespace RenuevoPresenter.Host.Tests.Update;

public sealed class ResumableDownloaderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("renuevo-updates").FullName;
    private readonly HttpListener _listener = new();
    private readonly string _url;
    private readonly byte[] _file = new byte[1_000_000];
    private readonly List<long> _starts = [];
    private int _cuts;
    private bool _ranges = true;
    private HttpStatusCode? _refuse;

    public ResumableDownloaderTests()
    {
        new Random(7).NextBytes(_file);
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _url = $"http://127.0.0.1:{port}/app.nupkg";
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(ServeAsync);
    }

    private string Target => Path.Combine(_dir, "app.nupkg");
    private string Parts => Path.Combine(_dir, "partes");
    private ResumableDownloader Downloader() => new(Parts, TimeSpan.Zero);

    // manda el archivo; mientras queden cortes, manda 400 KB y corta la conexión
    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); } catch { return; }
            try
            {
                var range = _ranges ? context.Request.Headers["Range"] : null;
                var from = range is null ? 0 : long.Parse(range["bytes=".Length..].TrimEnd('-'));
                _starts.Add(from);
                var response = context.Response;
                if (_refuse is { } status)
                {
                    response.StatusCode = (int)status;
                    response.Close();
                    continue;
                }
                if (from >= _file.Length)
                {
                    response.StatusCode = 416;
                    response.Headers["Content-Range"] = $"bytes */{_file.Length}";
                    response.Close();
                    continue;
                }
                if (range is not null)
                {
                    response.StatusCode = 206;
                    response.Headers["Content-Range"] = $"bytes {from}-{_file.Length - 1}/{_file.Length}";
                }
                response.ContentLength64 = _file.Length - from;
                var cut = _cuts > 0;
                var count = cut ? (int)Math.Min(400_000, _file.Length - from) : (int)(_file.Length - from);
                await response.OutputStream.WriteAsync(_file.AsMemory((int)from, count));
                await response.OutputStream.FlushAsync();
                if (cut)
                {
                    _cuts--;
                    await Task.Delay(200); // que llegue lo mandado antes del corte
                    response.Abort();
                }
                else
                {
                    response.Close();
                }
            }
            catch (Exception) { /* el cliente se fue */ }
        }
    }

    [Fact]
    public async Task AfterACut_ContinuesFromWhereItWas()
    {
        _cuts = 1;
        var seen = new List<int>();
        await Downloader().DownloadFile(_url, Target, seen.Add);

        Assert.Equal(_file, await File.ReadAllBytesAsync(Target));
        Assert.Equal(2, _starts.Count);
        Assert.True(_starts[1] > 0, "volvió a empezar de cero");
        Assert.Equal(seen.Order(), seen); // el porcentaje nunca retrocede
        Assert.Equal(100, seen[^1]);
        Assert.Empty(Directory.GetFiles(Parts));
    }

    [Fact]
    public async Task ClosingTheApp_KeepsWhatArrived_ForTheNextTime()
    {
        using var closing = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Downloader().DownloadFile(_url, Target,
            percent => { if (percent >= 30) closing.Cancel(); }, cancelToken: closing.Token));
        var kept = new FileInfo(Assert.Single(Directory.GetFiles(Parts))).Length;
        Assert.InRange(kept, 1, _file.Length - 1);

        await Downloader().DownloadFile(_url, Target, _ => { }); // otra vez abierta

        Assert.Equal(kept, _starts[^1]);
        Assert.Equal(_file, await File.ReadAllBytesAsync(Target));
    }

    [Fact]
    public async Task ServerWithoutRanges_StartsOver_AndStillEndsRight()
    {
        _ranges = false;
        _cuts = 1;
        await Downloader().DownloadFile(_url, Target, _ => { });
        Assert.Equal(_file, await File.ReadAllBytesAsync(Target));
    }

    [Fact]
    public async Task AlreadyComplete_IsUsedAsIs()
    {
        _cuts = 1;
        await Downloader().DownloadFile(_url, Target, _ => { });
        // se cerró justo entre terminar de bajar y mover el archivo
        using var closing = new CancellationTokenSource();
        try { await Downloader().DownloadFile(_url, Target, p => { if (p > 10) closing.Cancel(); }, cancelToken: closing.Token); }
        catch (OperationCanceledException) { }
        await File.WriteAllBytesAsync(Assert.Single(Directory.GetFiles(Parts)), _file);

        await Downloader().DownloadFile(_url, Target, _ => { });

        Assert.Equal(_file.Length, _starts[^1]);
        Assert.Equal(_file, await File.ReadAllBytesAsync(Target));
    }

    [Fact]
    public async Task MissingFile_FailsAtOnce_WithoutInsisting()
    {
        _refuse = HttpStatusCode.NotFound;
        await Assert.ThrowsAsync<HttpRequestException>(() => Downloader().DownloadFile(_url, Target, _ => { }));
        Assert.Single(_starts);
    }

    public void Dispose()
    {
        _listener.Close();
        Directory.Delete(_dir, recursive: true);
    }
}
