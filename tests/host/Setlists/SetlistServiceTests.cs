using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Deliveries;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Setlists;

namespace RenuevoPresenter.Host.Tests.Setlists;

/// <summary>El servicio entero contra un Renuevo Music de mentira que cumple el contrato.</summary>
public sealed class SetlistServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 26);
    private const string Meeting = "aaaaaaaa-0000-4000-8000-000000000001";
    private const string LongLyrics = "Uno dos tres cuatro\ncinco seis siete\n\nocho nueve diez once\ndoce trece catorce";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"renuevo-setlist-{Guid.NewGuid():N}.db");
    private readonly FakeMusic _music = new();
    private readonly Database _db;
    private readonly SongStore _songs;
    private readonly ServiceStore _service;
    private readonly DeliveryStore _deliveries;
    private readonly ProjectionService _projection = new();
    private readonly List<string> _notices = [];
    private SetlistService _setlists;
    private bool _canCreate = true;

    public SetlistServiceTests()
    {
        _db = new Database(_path);
        _songs = new SongStore(_db);
        _service = new ServiceStore(_db);
        _deliveries = new DeliveryStore(_db);
        _setlists = NewService();
    }

    private SetlistService NewService() => new(_db, new SetlistClient(_music.Url, TimeSpan.FromSeconds(5)), _songs, _service,
        _deliveries, _projection, () => _canCreate, _notices.Add);

    public void Dispose()
    {
        _setlists.Dispose();
        _music.Dispose();
        _db.Dispose();
        File.Delete(_path);
    }

    private static string SongId(int n) => $"bbbbbbbb-0000-4000-8000-{n:D12}";
    private static string LocalId(int n) => SongId(n).Replace("-", "");
    private static object Song(int n, string title, string? lyrics = null) =>
        new { itemId = Guid.NewGuid(), songId = SongId(n), title, lyrics = lyrics ?? $"Letra propia de {title}" };
    private static object List(DateOnly date, string type, params object[] list) =>
        new { id = Meeting, date = date.ToString("yyyy-MM-dd"), type, name = "Jóvenes", songs = list };

    private void Send(params object[] list) => _music.Services = [List(Today, "sabado_jovenes", list)];
    private Task Run(DateOnly? today = null) => _setlists.RunOnceAsync(today ?? Today);
    private string[] Titles => [.. _service.List().Select(i => i.Title)];
    private void PutLive(string id) => _projection.SetLive(new LiveItem("x", "song", [new SlideData("uno")], id));

    private void PlaceSermon()
    {
        // el instante en que ya está en Servicio y todavía no se anotó con qué ítem entró
        _service.Add("html", "abc", "Prédica");
        _deliveries.Save(new Delivery("d1", 1, Today, "zip", "Prédica", "ready", "html", "abc", null, 0, 2));
    }

    [Fact]
    public async Task TodaysSongs_EnterInOrder_NothingIsProjected_AndTheOperatorIsTold()
    {
        Send(Song(1, "Uno"), Song(2, "Dos"), Song(3, "Tres"));
        await Run();
        await Run();

        Assert.Equal(["Uno", "Dos", "Tres"], Titles);
        Assert.All(_service.List(), i => Assert.Equal("song", i.Kind));
        Assert.Null(_projection.State.ItemId);
        Assert.Contains("3 canciones", Assert.Single(_notices));
        Assert.All(_music.SentCode, Assert.False);
    }

    [Fact]
    public async Task SongsGoBeforeTheSermon_EvenIfItArrivedFirst_AndAfterWhatWasAlreadyThere()
    {
        _service.Add("song", "vieja", "De antes");
        PlaceSermon();
        Send(Song(1, "Uno"), Song(2, "Dos"));
        await Run();
        Assert.Equal(["De antes", "Uno", "Dos", "Prédica"], Titles);
    }

    [Fact]
    public async Task OtherDays_AreKept_AndEnterThatDay_WithoutInternet_EvenAfterRestarting()
    {
        _music.Services = [List(Today.AddDays(2), "domingo_general", Song(1, "Uno"))];
        await Run();
        Assert.Empty(_service.List());

        _music.Down = true;
        _setlists.Dispose();
        _setlists = NewService();
        await Run(Today.AddDays(2));
        Assert.Equal(["Uno"], Titles);
    }

    [Fact]
    public async Task KidsMeeting_IsNotPlaced()
    {
        _music.Services = [List(Today, "domingo_ninos", Song(1, "Uno"))];
        await Run();
        Assert.Empty(_service.List());
        Assert.Empty(_songs.List(null));
    }

    [Fact]
    public async Task SongIsFound_ByIdBeforeTitle()
    {
        _songs.ApplyRemote(LocalId(1), "Con otro nombre", "otra", "2026-01-01", null);
        _songs.Create("Uno", "x");
        Send(Song(1, "Uno"));
        await Run();
        Assert.Equal(LocalId(1), Assert.Single(_service.List()).RefId);
    }

    [Fact]
    public async Task SongIsFound_ByTitle_IgnoringCaseAccentsAndPunctuation_AndItsLyricsAreNeverTouched()
    {
        var mine = _songs.Create("ya no soy esclavo", "mi letra");
        Send(Song(1, "¡Ya  No Soy Esclavó!", LongLyrics));
        await Run();
        Assert.Equal(mine.Id, Assert.Single(_service.List()).RefId);
        Assert.Equal(mine, _songs.Get(mine.Id));
        Assert.Single(_songs.List(null));
    }

    [Fact]
    public async Task SongIsFound_ByAlmostTheSameLyrics()
    {
        var mine = _songs.Create("dos o tres", LongLyrics.ToUpperInvariant().Replace("\n\n", "\n") + "\nquince");
        _songs.Create("Otra", "nada que ver con la letra de la canción que se busca acá");
        Send(Song(1, "2 o 3", LongLyrics + "\n\n" + LongLyrics));
        await Run();
        Assert.Equal(mine.Id, Assert.Single(_service.List()).RefId);
        Assert.Equal(2, _songs.List(null).Count);
    }

    [Fact]
    public async Task ShortOrPartlySharedLyrics_AreNotTheSameSong()
    {
        _songs.Create("Corta", "Santo santo");
        _songs.Create("Enganchado", LongLyrics + "\n\n" + string.Join(' ', Enumerable.Range(1, 40).Select(n => $"palabra{n}")));
        Send(Song(1, "Nueva", LongLyrics), Song(2, "Mini", "Santo santo"));
        await Run();
        Assert.Equal([LocalId(1), LocalId(2)], _service.List().Select(i => i.RefId!));
    }

    [Fact]
    public async Task UnknownSong_IsCreated_WithItsOwnId_AndPendingToSync()
    {
        Send(Song(1, "Nueva", LongLyrics));
        await Run();
        var song = _songs.Get(LocalId(1))!;
        Assert.Equal(("Nueva", LongLyrics), (song.Title, song.Lyrics));
        Assert.True(_songs.GetSyncRow(song.Id)!.Dirty);
    }

    [Fact]
    public async Task DeletedSong_ComesBack_WhenAMeetingNeedsIt()
    {
        _songs.ApplyRemote(LocalId(1), "Uno", "vieja", "2026-01-01", "2026-01-02");
        Send(Song(1, "Uno", LongLyrics));
        await Run();
        Assert.Equal(LongLyrics, _songs.Get(LocalId(1))!.Lyrics);
    }

    [Fact]
    public async Task BeforeTheFirstSync_NothingIsCreated_AndTheSongEntersLaterInItsPlace()
    {
        _canCreate = false;
        _songs.Create("Uno", "a");
        _songs.Create("Tres", "c");
        Send(Song(1, "Uno"), Song(2, "Dos"), Song(3, "Tres"));
        await Run();
        Assert.Equal(["Uno", "Tres"], Titles);

        var pulled = new string('c', 32);
        _songs.ApplyRemote(pulled, "Dos", "de la base compartida", "2026-01-01", null);
        _canCreate = true;
        await Run();
        Assert.Equal(["Uno", "Dos", "Tres"], Titles);
        Assert.Equal(pulled, _service.List()[1].RefId);
        Assert.Equal(3, _songs.List(null).Count);
    }

    [Fact]
    public async Task SongWithoutLyrics_ThatIsNotInTheLibrary_IsNotCreated_AndTheOperatorIsToldOnce()
    {
        Send(Song(1, "Uno"), Song(2, "Sin letra", ""));
        await Run();
        await Run();
        Assert.Equal(["Uno"], Titles);
        Assert.Single(_songs.List(null));
        Assert.Single(_notices, n => n.Contains("«Sin letra»"));
    }

    [Fact]
    public async Task RemovedByHand_DoesNotComeBack_EvenIfTheListChanges()
    {
        Send(Song(1, "Uno"), Song(2, "Dos"));
        await Run();
        _service.Remove(_service.List()[0].Id);
        Send(Song(1, "Uno"), Song(2, "Dos"), Song(3, "Tres"));
        await Run();
        Assert.Equal(["Dos", "Tres"], Titles);
        _service.Clear();
        await Run();
        Assert.Empty(_service.List());
    }

    [Fact]
    public async Task ReorderedByHand_StaysLikeThat()
    {
        Send(Song(1, "Uno"), Song(2, "Dos"), Song(3, "Tres"));
        await Run();
        _service.Reorder([.. _service.List().Reverse().Select(i => i.Id)]);
        await Run();
        Assert.Equal(["Tres", "Dos", "Uno"], Titles);
    }

    [Fact]
    public async Task ChangedList_AddsTheNewInItsPlace_AndTakesOutOnlyWhatItHadPut()
    {
        var manual = _songs.Create("A mano", "x");
        _service.Add("song", manual.Id, manual.Title);
        Send(Song(1, "Uno"), Song(4, "A mano"), Song(2, "Dos"));
        await Run();
        Assert.Equal(["Uno", "A mano", "Dos"], Titles); // no se repite

        Send(Song(1, "Uno"), Song(3, "Tres"));
        await Run();
        Assert.Equal(["Uno", "Tres", "A mano"], Titles);
    }

    [Fact]
    public async Task TakenOutOfTheList_WhileOnAir_StaysUntilItIsOver()
    {
        Send(Song(1, "Uno"), Song(2, "Dos"));
        await Run();
        PutLive(LocalId(1));
        var before = _projection.State;
        Send(Song(2, "Dos"));
        await Run();
        Assert.Equal(["Uno", "Dos"], Titles);
        Assert.Same(before, _projection.State);

        PutLive(LocalId(2));
        await Run();
        Assert.Equal(["Dos"], Titles);
    }

    [Theory]
    [InlineData("""{"services":[]}""")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"services":null}""")]
    [InlineData("<html>")]
    [InlineData("""{"services":[{"id":"aaaaaaaa-0000-4000-8000-000000000001","date":"2026-12-26","type":"x","name":"J","songs":[]}]}""")]
    [InlineData("""{"services":[{"id":"aaaaaaaa-0000-4000-8000-000000000001","date":"2026-12-26","type":"x","name":"J","songs":[7,{"songId":"no"}]}]}""")]
    public async Task EmptyOrStrangeAnswer_ChangesNothing_NotEvenWhatWasSaved(string raw)
    {
        Send(Song(1, "Uno"));
        await Run();
        _music.Raw = raw;
        await Run();
        Assert.Equal(["Uno"], Titles);

        // lo guardado para otro día tampoco se pierde
        _music.Raw = null;
        _music.Services = [List(Today.AddDays(1), "domingo_general", Song(2, "Dos"))];
        await Run();
        _music.Raw = raw.Replace("2026-12-26", "2026-12-27");
        await Run();
        await Run(Today.AddDays(1));
        Assert.Contains("Dos", Titles);
    }

    [Fact]
    public async Task InvalidSong_IsSkipped_ButDoesNotTakeOutTheOthers()
    {
        Send(Song(1, "Uno"), Song(2, "Dos"));
        await Run();
        Send(Song(2, "Dos"), new { songId = "roto" }, Song(3, "Tres"));
        await Run();
        Assert.Equal(["Uno", "Dos", "Tres"], Titles);
    }

    [Fact]
    public async Task SongLeftFromAnEarlierMeeting_MovesToItsNewPlace()
    {
        Send(Song(1, "Uno"), Song(2, "Dos"));
        await Run();
        var next = Today.AddDays(7);
        _music.Services = [List(next, "sabado_jovenes", Song(3, "Tres"), Song(1, "Uno"))];
        await Run(next);
        Assert.Equal(["Dos", "Tres", "Uno"], Titles);
    }

    private sealed class FakeMusic : IDisposable
    {
        private readonly HttpListener _listener = new();
        public string Url { get; }
        public object[] Services { get; set; } = [];
        public string? Raw { get; set; }
        public bool Down { get; set; }
        public List<bool> SentCode { get; } = [];

        public FakeMusic()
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
                        SentCode.Add(context.Request.Headers["x-church-code"] is not null);
                        context.Response.StatusCode = Down ? 503
                            : context.Request.Url!.AbsolutePath == "/api/presenter/servicios" ? 200 : 404;
                        var body = Raw is null ? JsonSerializer.SerializeToUtf8Bytes(new { services = Services })
                            : System.Text.Encoding.UTF8.GetBytes(Raw);
                        await context.Response.OutputStream.WriteAsync(body);
                        context.Response.Close();
                    }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
                    {
                    }
                }
            });
        }

        public void Dispose() => _listener.Close();
    }
}
