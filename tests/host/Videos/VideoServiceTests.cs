using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Videos;

namespace RenuevoPresenter.Host.Tests.Videos;

/// <summary>El servicio entero contra un Renuevo Media de mentira que cumple el contrato.</summary>
public sealed class VideoServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2027, 1, 9);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeMedia _site = new();
    private readonly Database _db;
    private readonly MediaStore _media;
    private readonly ProjectionService _projection = new();
    private readonly List<string> _notices = [];
    private VideoService _videos;

    public VideoServiceTests()
    {
        Directory.CreateDirectory(_root);
        _db = new Database(Path.Combine(_root, "test.db"));
        _media = new MediaStore(_db);
        _videos = NewService();
    }

    private string MediaDir => Path.Combine(_root, "media");
    private VideoService NewService() => new(_db, new VideoClient(_site.Url, TimeSpan.FromSeconds(5)), _media,
        _projection, MediaDir, _notices.Add);
    private Task Run(DateOnly? today = null) => _videos.RunOnceAsync(today ?? Today);
    private string[] Names => [.. _media.List("video").Select(v => v.OriginalName)];
    private string[] Files => Directory.Exists(MediaDir) ? [.. Directory.GetFiles(MediaDir).Select(f => Path.GetFileName(f)!).Order()] : [];

    public void Dispose()
    {
        _videos.Dispose();
        _site.Dispose();
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task AVideoForAnotherDay_IsDownloaded_AndTheOperatorIsToldOnce_NothingIsProjected()
    {
        var hash = _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today.AddDays(3), "contenido");
        await Run();
        await Run();

        var video = Assert.Single(_media.List("video"));
        Assert.Equal("Jóvenes · 12/01", video.OriginalName);
        Assert.Equal("pending", video.Status); // la cola comprueba que esta compu lo pueda reproducir
        Assert.Equal([$"{hash}.jpg", $"{hash}.mp4"], Files);
        Assert.Equal("contenido", File.ReadAllText(Path.Combine(MediaDir, $"{hash}.mp4")));
        Assert.Equal("Llegó el video «Jóvenes» para Reunión de jóvenes, 12/01. Está en Videos.", Assert.Single(_notices));
        Assert.Null(_projection.State.BackgroundUrl);
        Assert.Equal(1, _site.Hits["/presenter/jovenes.mp4"]);
        Assert.All(_site.SentCode, Assert.False);
    }

    [Fact]
    public async Task ItIsNotUploadedToTheSharedDatabase()
    {
        _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "contenido");
        await Run();
        _media.SetReady(_media.List("video")[0].Id, _media.List("video")[0].File!);
        Assert.Empty(_media.ListDirtyReady());
    }

    [Fact]
    public async Task OnTheDay_ReopeningTheApp_RemindsWhichVideoItIs()
    {
        _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "contenido");
        await Run(Today.AddDays(-1));
        _notices.Clear();
        _videos.Dispose();
        _videos = NewService();
        await Run();
        await Run();
        Assert.Equal("Para hoy: video «Jóvenes» (Reunión de jóvenes). Está en Videos.", Assert.Single(_notices));
    }

    [Fact]
    public async Task PastMeetings_AreNotDownloaded()
    {
        _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today.AddDays(-1), "contenido");
        await Run();
        Assert.Empty(Names);
        Assert.Empty(_notices);
    }

    [Fact]
    public async Task WhatTheOperatorRemoved_DoesNotComeBack()
    {
        _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "contenido");
        await Run();
        _media.Remove(_media.List("video")[0].Id);
        _notices.Clear();
        _videos.Dispose();
        _videos = NewService();
        await Run();
        Assert.Empty(Names);
        Assert.Empty(_notices);
        Assert.Equal(1, _site.Hits["/presenter/jovenes.mp4"]);
    }

    [Fact]
    public async Task ACorrection_ReplacesTheOldOne_ButNotWhileItIsOnAir()
    {
        var old = _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "viejo");
        await Run();
        _projection.SetBackground($"/media/{old}.mp4", "video");
        var fixedOne = _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "corregido");
        await Run();
        Assert.Equal(2, Names.Length);
        Assert.Contains($"{old}.mp4", Files);
        Assert.Equal($"/media/{old}.mp4", _projection.State.BackgroundUrl);

        _projection.SetBackground(null, null);
        await Run();
        Assert.Equal(fixedOne, Assert.Single(_media.List("video")).Hash);
        Assert.Equal([$"{fixedOne}.jpg", $"{fixedOne}.mp4"], Files);
    }

    [Fact]
    public async Task AVideoTheOperatorAlreadyHad_IsNotDownloaded_NorRemovedByACorrection()
    {
        var hash = _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "contenido");
        _media.Create(hash, "video", "mio.mp4");
        await Run();
        Assert.False(_site.Hits.ContainsKey("/presenter/jovenes.mp4"));
        _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "corregido");
        await Run();
        Assert.Contains("mio.mp4", Names);
        Assert.Equal(2, Names.Length);
    }

    [Fact]
    public async Task ADamagedVideo_LeavesNothing_DoesNotStopTheOthers_AndIsTriedAgain()
    {
        _site.Publish("danado", "Dañado", "Reunión de jóvenes", Today, "contenido");
        _site.Files["/presenter/danado.mp4"] = Encoding.UTF8.GetBytes("contenidX");
        var good = _site.Publish("bueno", "Bueno", "Reunión general", Today.AddDays(1), "otro");
        await Run();
        Assert.Equal(["Bueno · 10/01"], Names);
        Assert.Equal([$"{good}.jpg", $"{good}.mp4"], Files);

        _site.Files["/presenter/danado.mp4"] = Encoding.UTF8.GetBytes("contenido");
        await Run();
        Assert.Equal(2, Names.Length);
    }

    [Theory]
    [InlineData("""{"videos":[{"id":"x"}]}""")]
    [InlineData("""{"videos":null}""")]
    [InlineData("<html>")]
    [InlineData("""{"videos":[{"id":"x","title":"X","meeting":"Y","date":"2027-01-09","file":"../../api/x.mp4","size":1,"sha256":"aa"}]}""")]
    public async Task AStrangeAnswer_ChangesNothing(string raw)
    {
        _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "contenido");
        await Run();
        _site.Raw = raw;
        await Run();
        Assert.Equal(["Jóvenes · 09/01"], Names);
    }

    [Fact]
    public async Task WithoutInternet_WhatArrivedStays()
    {
        _site.Publish("jovenes", "Jóvenes", "Reunión de jóvenes", Today, "contenido");
        await Run();
        _site.Down = true;
        await Run();
        Assert.Equal(["Jóvenes · 09/01"], Names);
    }

    private sealed class FakeMedia : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Dictionary<string, object> _videos = [];
        public string Url { get; }
        public Dictionary<string, byte[]> Files { get; } = [];
        public Dictionary<string, int> Hits { get; } = [];
        public List<bool> SentCode { get; } = [];
        public string? Raw { get; set; }
        public bool Down { get; set; }

        public FakeMedia()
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
                        var context = await _listener.GetContextAsync();
                        var path = context.Request.Url!.AbsolutePath;
                        SentCode.Add(context.Request.Headers["x-church-code"] is not null);
                        Hits[path] = Hits.GetValueOrDefault(path) + 1;
                        var body = path == "/presenter/videos.json"
                            ? Raw is null ? JsonSerializer.SerializeToUtf8Bytes(new { videos = _videos.Values }) : Encoding.UTF8.GetBytes(Raw)
                            : Files.GetValueOrDefault(path);
                        context.Response.StatusCode = Down ? 503 : body is null ? 404 : 200;
                        await context.Response.OutputStream.WriteAsync(body ?? []);
                        context.Response.Close();
                    }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
                    {
                    }
                }
            });
        }

        public string Publish(string id, string title, string meeting, DateOnly date, string content)
        {
            var bytes = Encoding.UTF8.GetBytes(content);
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            Files[$"/presenter/{id}.mp4"] = bytes;
            Files[$"/presenter/{id}.jpg"] = [1, 2, 3];
            _videos[id] = new
            {
                id, title, meeting, date = date.ToString("yyyy-MM-dd"), file = $"{id}.mp4", size = bytes.Length, sha256 = hash,
            };
            return hash;
        }

        public void Dispose() => _listener.Close();
    }
}
