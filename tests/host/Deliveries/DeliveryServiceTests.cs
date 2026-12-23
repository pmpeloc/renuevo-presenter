using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Deliveries;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Server;

namespace RenuevoPresenter.Host.Tests.Deliveries;

/// <summary>El servicio entero contra un sitio de mentira que cumple el contrato del plan.</summary>
public class DeliveryServiceTests : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 12, 27);
    private const string Id = "11111111-1111-1111-1111-111111111111";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
    private readonly HttpClient _http = new();
    private FakeSite _site = null!;
    private Database _db = null!;
    private ServiceStore _service = null!;
    private ProjectionService _projection = null!;
    private DeliveryService _deliveries = null!;
    private AppServer _server = null!;
    private Func<string, string, Task<int>>? _export;
    private int _exports;

    private string Decks => Path.Combine(_root, "decks");
    private string Pptx => Path.Combine(_root, "pptx");
    private string Work => Path.Combine(_root, "work");

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "index.html"), "<html></html>");
        _site = new FakeSite();
        _db = new Database(Path.Combine(_root, "test.db"));
        _service = new ServiceStore(_db);
        _projection = new ProjectionService();
        _export = (_, stills) =>
        {
            _exports++;
            Directory.CreateDirectory(stills);
            File.WriteAllText(Path.Combine(stills, "1.png"), "");
            File.WriteAllText(Path.Combine(stills, "2.png"), "");
            return Task.FromResult(2);
        };
        _deliveries = NewService();
        _server = await AppServer.StartAsync(_root, port: 0, projection: _projection, service: _service,
            decksDir: Decks, deliveries: _deliveries);
    }

    private DeliveryService NewService(string? code = "codigo") => new(new DeliveryStore(_db),
        new DeliveryClient(_site.Url, TimeSpan.FromSeconds(5)), _service, _projection, () => code, Work, Decks, Pptx, _export);

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
        _deliveries.Dispose();
        _site.Dispose();
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // lo que hace la ventana del operador con cada .zip pendiente
    private async Task ImportPending()
    {
        foreach (var deck in _deliveries.Pending())
        {
            var form = new MultipartFormDataContent();
            foreach (var path in deck.Files)
            {
                var bytes = await _http.GetByteArrayAsync(new Uri(_server.BaseUri, $"/api/deliveries/{deck.Id}/{deck.Version}/files/{path}"));
                form.Add(new ByteArrayContent(bytes), "files", path);
            }
            form.Add(new StringContent(deck.Files.First(f => f.EndsWith(".html"))), "entry");
            form.Add(new StringContent(deck.Title), "title");
            form.Add(new StringContent("""["uno","dos"]"""), "notes");
            form.Add(new StringContent(deck.Id), "delivery");
            form.Add(new StringContent(deck.Version.ToString()), "deliveryVersion");
            (await _http.PostAsync(new Uri(_server.BaseUri, "/api/decks/upload"), form)).EnsureSuccessStatusCode();
        }
    }

    private async Task Cycle(DateOnly? today = null)
    {
        await _deliveries.RunOnceAsync(today ?? Today);
        await ImportPending();
        await _deliveries.RunOnceAsync(today ?? Today);
    }

    private static byte[] Zip(params (string Path, string Content)[] files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(content);
            }
        }
        return stream.ToArray();
    }

    private static byte[] Deck(string text) => Zip(("Navidad/index.html", $"<section class=slide>{text}</section>"), ("Navidad/img/a.jpg", "jpg"));

    private void PutLive(string refId) =>
        _projection.SetLive(new LiveItem("x", "html", [new SlideData("uno")], $"deck:{refId}", "/x"));

    [Fact]
    public async Task ZipForToday_LandsInTheService_WithNoticeAndReceipt_AndNothingIsProjected()
    {
        _site.Send(Id, 1, Today, "Que Jesús crezca", "zip", Deck("v1"));

        await Cycle();

        var item = Assert.Single(_service.List());
        Assert.Equal(("html", "Que Jesús crezca"), (item.Kind, item.Title));
        Assert.True(File.Exists(Path.Combine(Decks, item.RefId!, "Navidad", "img", "a.jpg")));
        Assert.Null(_projection.State.ItemId);
        Assert.Contains("Llegó «Que Jesús crezca» · 2 placas", Assert.Single(_deliveries.Notices()).Text);
        var receipt = Assert.Single(_site.Receipts);
        Assert.Equal("ready", receipt.GetProperty("status").GetString());
        Assert.Equal(2, receipt.GetProperty("slides").GetInt32());
        Assert.Equal(Environment.MachineName, receipt.GetProperty("device").GetString());
        Assert.Empty(Directory.GetFileSystemEntries(Work));
        Assert.All(_site.FileRequestsWithCode, Assert.False); // el código no viaja a la dirección del archivo
    }

    [Fact]
    public async Task RunningAgain_NeitherDownloadsNorAddsTwice()
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        await Cycle();
        await Cycle();

        Assert.Single(_service.List());
        Assert.Equal(1, _site.Downloads);
        Assert.Single(_site.Receipts);
    }

    [Fact]
    public async Task FutureDelivery_IsReadyAheadOfTime_AndEntersThatDay_WithoutInternet()
    {
        _site.Send(Id, 1, Today.AddDays(2), "Martes", "zip", Deck("v1"));
        await Cycle();
        Assert.Empty(_service.List());
        Assert.Equal("ready", Assert.Single(_site.Receipts).GetProperty("status").GetString());

        _site.Down = true;
        await _deliveries.RunOnceAsync(Today.AddDays(2));

        Assert.Equal("Martes", Assert.Single(_service.List()).Title);
    }

    [Fact]
    public async Task Correction_ReplacesTheOldOne_InTheSamePlace_AndDeletesItFromDisk()
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        await Cycle();
        _service.Add("song", "s1", "Canción");
        var old = _service.List()[0];

        _site.Send(Id, 2, Today, "Prédica corregida", "zip", Deck("v2"));
        await Cycle();

        var items = _service.List();
        Assert.Equal(["Prédica corregida", "Canción"], items.Select(i => i.Title));
        Assert.Equal(old.Id, items[0].Id);
        Assert.NotEqual(old.RefId, items[0].RefId);
        Assert.False(Directory.Exists(Path.Combine(Decks, old.RefId!)));
        Assert.Equal([1, 2], _site.Receipts.Select(r => r.GetProperty("version").GetInt32()));
        Assert.Equal(items[0].RefId, _deliveries.Replaced()[old.RefId!].RefId);
    }

    [Fact]
    public async Task Correction_WhileTheOldOneIsOnAir_LeavesTheProjectionAlone()
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        await Cycle();
        var old = _service.List()[0].RefId!;
        PutLive(old);
        var before = _projection.State;

        _site.Send(Id, 2, Today, "Prédica", "zip", Deck("v2"));
        await Cycle();

        Assert.Same(before, _projection.State);
        Assert.True(Directory.Exists(Path.Combine(Decks, old)));
        var notice = _deliveries.Notices()[^1];
        Assert.True(notice.Sticky);
        Assert.Contains("Hay una versión nueva de «Prédica»", notice.Text);

        // al pasar a otra cosa, el aviso se va solo y la vieja se borra
        var changed = new TaskCompletionSource();
        _deliveries.Changed += () => changed.TrySetResult();
        PutLive(_service.List()[0].RefId!);
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.DoesNotContain(_deliveries.Notices(), n => n.Sticky);
        await _deliveries.RunOnceAsync(Today);
        Assert.False(Directory.Exists(Path.Combine(Decks, old)));
    }

    [Fact]
    public async Task RemovedByHand_DoesNotComeBack_UnlessAnotherVersionArrives()
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        await Cycle();
        _service.Clear();
        await Cycle();
        Assert.Empty(_service.List());

        _site.Send(Id, 2, Today, "Prédica", "zip", Deck("v2"));
        await Cycle();
        Assert.Single(_service.List());
    }

    [Theory]
    [InlineData("short")]
    [InlineData("altered")]
    [InlineData("long")]
    public async Task DamagedDownload_LeavesNothing_AndRecoversByItself(string damage)
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        _site.Damage = damage;
        await Cycle();
        Assert.Empty(_service.List());
        Assert.Empty(_deliveries.Pending());
        Assert.Empty(Directory.GetFileSystemEntries(Work));

        _site.Damage = null;
        await Cycle();
        Assert.Single(_service.List());
    }

    [Theory]
    [InlineData("../evil.html", "rutas inválidas")]
    [InlineData("C:/evil.html", "rutas inválidas")]
    [InlineData("Navidad/nota.txt", "no trae diapositivas")]
    public async Task BadZip_IsRejected_AndThePanelLearnsWhy(string path, string reason)
    {
        _site.Send(Id, 1, Today, "Rara", "zip", Zip((path, "x")));

        await Cycle();

        Assert.Empty(_service.List());
        var receipt = Assert.Single(_site.Receipts);
        Assert.Equal("error", receipt.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, receipt.GetProperty("slides").ValueKind);
        Assert.Contains(reason, receipt.GetProperty("message").GetString());
        Assert.False(File.Exists(Path.Combine(_root, "evil.html")));
    }

    [Fact]
    public async Task FailedCorrection_KeepsThePreviousVersionInTheService()
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        await Cycle();
        var old = _service.List()[0];
        _site.Send(Id, 2, Today, "Prédica", "zip", Zip(("a.txt", "x")));
        await Cycle();

        Assert.Equal(old, Assert.Single(_service.List()));
        Assert.True(Directory.Exists(Path.Combine(Decks, old.RefId!)));
        Assert.Equal("error", _site.Receipts[^1].GetProperty("status").GetString());
    }

    [Fact]
    public async Task Pptx_IsImported_AndWaitsWhileAnotherPowerPointIsOnAir()
    {
        _projection.SetLive(new LiveItem("Otro", "pptx", [new SlideData("")], "pptx:abc"));
        _site.Send(Id, 1, Today, "Anuncios", "pptx", Encoding.UTF8.GetBytes("pptx de prueba"));
        await Cycle();
        Assert.Equal(0, _exports);
        Assert.Empty(_service.List());

        _projection.SetLive(new LiveItem("Canción", "song", [new SlideData("a")], "s1"));
        await Cycle();

        var item = Assert.Single(_service.List());
        Assert.Equal("pptx", item.Kind);
        Assert.True(File.Exists(Path.Combine(Pptx, $"{item.RefId}.pptx")));
        Assert.Equal("Anuncios", File.ReadAllText(Path.Combine(Pptx, item.RefId!, "title.txt")));
        Assert.Equal(2, _site.Receipts[^1].GetProperty("slides").GetInt32());
    }

    [Fact]
    public async Task Pptx_WithoutPowerPoint_TellsThePanel()
    {
        _export = null;
        using var service = NewService();
        _site.Send(Id, 1, Today, "Anuncios", "pptx", Encoding.UTF8.GetBytes("pptx"));

        await service.RunOnceAsync(Today);

        Assert.Equal("Falta PowerPoint en esta compu.", Assert.Single(_site.Receipts).GetProperty("message").GetString());
    }

    [Fact]
    public async Task Correction_ThatChangesTheKind_AlsoChangesTheServiceItem()
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        await Cycle();
        _site.Send(Id, 2, Today, "Prédica", "pptx", Encoding.UTF8.GetBytes("pptx"));
        await Cycle();

        Assert.Equal("pptx", Assert.Single(_service.List()).Kind);
    }

    [Fact]
    public async Task Correction_ThatMovesTheDate_TakesTheOldOneOutOfToday()
    {
        _site.Send(Id, 1, Today, "Prédica", "zip", Deck("v1"));
        await Cycle();
        _site.Send(Id, 2, Today.AddDays(2), "Prédica", "zip", Deck("v2"));
        await Cycle();
        Assert.Empty(_service.List());

        await Cycle(Today.AddDays(2));
        Assert.Single(_service.List());
    }

    [Fact]
    public async Task RemovedInThePanel_BeforeItsDay_NeverEnters()
    {
        _site.Send(Id, 1, Today.AddDays(1), "Prédica", "zip", Deck("v1"));
        await Cycle();
        _site.Clear();
        await Cycle();
        await Cycle(Today.AddDays(1));

        Assert.Empty(_service.List());
    }

    [Fact]
    public async Task SiteDown_OrEmptyAnswerFromAnError_ChangesNothing()
    {
        _site.Send(Id, 1, Today.AddDays(1), "Prédica", "zip", Deck("v1"));
        await Cycle();
        _site.Down = true; // un 503 no es "no hay nada"
        await Cycle(Today.AddDays(1));
        Assert.Single(_service.List());
    }

    [Fact]
    public async Task WithoutChurchCode_NeverAsksTheSite()
    {
        using var service = NewService(code: null);
        await service.RunOnceAsync(Today);
        Assert.Equal(0, _site.Lists);
    }

    [Fact]
    public async Task InvalidEntries_AreSkipped_AndTheOthersStillArrive()
    {
        _site.Send("no-es-un-uuid", 1, Today, "Mala", "zip", Deck("a"));
        _site.Send("22222222-2222-2222-2222-222222222222", 1, Today, "Rara", "exe", Deck("b"));
        _site.Send(Id, 1, Today, "Buena", "zip", Deck("v1"));
        await Cycle();
        Assert.Equal("Buena", Assert.Single(_service.List()).Title);
    }

    [Fact]
    public async Task UploadingAStaleVersion_IsRejected()
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("<section class=slide></section>"), "files", "a.html" },
            { new StringContent("a.html"), "entry" },
            { new StringContent("""["uno"]"""), "notes" },
            { new StringContent(Id), "delivery" },
            { new StringContent("1"), "deliveryVersion" },
        };
        var response = await _http.PostAsync(new Uri(_server.BaseUri, "/api/decks/upload"), form);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(_service.List());
    }

    [Fact]
    public void Extract_StopsAtTheLimits_AndIgnoresMacFolders()
    {
        var path = Path.Combine(_root, "a.zip");
        File.WriteAllBytes(path, Zip(("a.html", new string('x', 5000)), ("__MACOSX/a.html", "x"), ("b.txt", "y")));

        Assert.Throws<InvalidDeliveryException>(() => DeliveryPackage.Extract(path, Path.Combine(_root, "x1"), maxFiles: 1));
        Assert.Throws<InvalidDeliveryException>(() => DeliveryPackage.Extract(path, Path.Combine(_root, "x2"), maxBytes: 4000));
        DeliveryPackage.Extract(path, Path.Combine(_root, "x3"), maxFiles: 2, maxBytes: 5001);
        Assert.False(Directory.Exists(Path.Combine(_root, "x3", "__MACOSX")));
    }

    private sealed class FakeSite : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Dictionary<string, (object Json, byte[] File)> _items = [];

        public string Url { get; }
        public List<JsonElement> Receipts { get; } = [];
        public List<bool> FileRequestsWithCode { get; } = [];
        public int Lists { get; private set; }
        public int Downloads { get; private set; }
        public bool Down { get; set; }
        public string? Damage { get; set; }

        public FakeSite()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
            probe.Stop();
            _listener.Prefixes.Add(Url + "/");
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    try
                    {
                        await Handle(await _listener.GetContextAsync());
                    }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
                    {
                    }
                }
            });
        }

        public void Send(string id, int version, DateOnly date, string title, string kind, byte[] file) =>
            _items[id] = (new
            {
                id, version, date = date.ToString("yyyy-MM-dd"), meeting = "Reunión General", title, kind, size = file.Length,
                sha256 = Convert.ToHexStringLower(SHA256.HashData(file)), url = $"{Url}/archivo/{id}",
            }, file);

        public void Clear() => _items.Clear();

        private async Task Handle(HttpListenerContext context)
        {
            var (request, response) = (context.Request, context.Response);
            var path = request.Url!.AbsolutePath;
            byte[] body = [];
            if (path.StartsWith("/archivo/"))
            {
                Downloads++;
                FileRequestsWithCode.Add(request.Headers["x-church-code"] is not null);
                body = [.. _items[path["/archivo/".Length..]].File];
                body = Damage switch
                {
                    "short" => body[..^5],
                    "long" => [.. body, 1, 2, 3],
                    "altered" => [.. body[..^1], (byte)(body[^1] ^ 1)],
                    _ => body,
                };
            }
            else if (request.Headers["x-church-code"] != "codigo")
            {
                response.StatusCode = 401;
            }
            else if (Down)
            {
                response.StatusCode = 503;
            }
            else if (path == "/api/presenter/entregas")
            {
                Lists++;
                body = JsonSerializer.SerializeToUtf8Bytes(new { today = "2026-12-27", deliveries = _items.Values.Select(i => i.Json) });
            }
            else
            {
                Receipts.Add((await JsonDocument.ParseAsync(request.InputStream)).RootElement);
                response.StatusCode = 204;
            }
            if (response.StatusCode != 204)
            {
                await response.OutputStream.WriteAsync(body);
            }
            response.Close();
        }

        public void Dispose() => _listener.Close();
    }
}
