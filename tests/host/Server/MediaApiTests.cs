using System.Net;
using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Media;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Server;

namespace RenuevoPresenter.Host.Tests.Server;

public class MediaApiTests : IAsyncLifetime
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private string _root = null!;
    private string _mediaDir = null!;
    private AppServer _server = null!;
    private Database _db = null!;
    private MediaStore _store = null!;
    private ProjectionService _projection = null!;
    private readonly HttpClient _client = new();

    public async Task InitializeAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
        _mediaDir = Path.Combine(_root, "media");
        Directory.CreateDirectory(_mediaDir);
        await File.WriteAllTextAsync(Path.Combine(_root, "index.html"), "<html></html>");
        _db = new Database(Path.Combine(_root, "test.db"));
        _store = new MediaStore(_db);
        _projection = new ProjectionService();
        // cola sin arrancar: lo subido queda 'pending' y no hace falta FFmpeg
        var queue = new IngestQueue(_store, _ => Task.FromResult("x"));
        _server = await AppServer.StartAsync(_root, port: 0, projection: _projection,
            media: new AppServer.MediaOptions(_store, queue, _mediaDir, _ => { }, UseAfter: TimeSpan.FromMilliseconds(100)));
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _server.DisposeAsync();
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private Uri Url(string path) => new(_server.BaseUri, path);

    private static StringContent Json(object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    private async Task<JsonElement> GetJson(string path)
        => JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync(Url(path)));

    private MediaRecord ReadyVideo()
    {
        var media = _store.Create(Hash, "video", "fondo.mp4");
        _store.SetReady(media.Id, $"{Hash}.mp4");
        File.WriteAllText(Path.Combine(_mediaDir, $"{Hash}.mp4"), "video");
        File.WriteAllText(Path.Combine(_mediaDir, $"{Hash}.jpg"), "miniatura");
        return media;
    }

    private Task<HttpResponseMessage> Upload(string name, string content, string? folderId = null)
    {
        var form = new MultipartFormDataContent { { new StringContent(content), "files", name } };
        if (folderId is not null)
        {
            form.Add(new StringContent(folderId), "folderId");
        }
        return _client.PostAsync(Url("/api/media/upload"), form);
    }

    [Fact]
    public async Task Delete_RemovesFilesAndHidesTheMedia()
    {
        var media = ReadyVideo();
        File.WriteAllText(Path.Combine(_mediaDir, "otro.mp4"), "ajeno");

        var response = await _client.DeleteAsync(Url($"/api/media/{media.Id}"));

        response.EnsureSuccessStatusCode();
        Assert.Equal(0, (await GetJson("/api/media?kind=video")).GetArrayLength());
        Assert.False(File.Exists(Path.Combine(_mediaDir, $"{Hash}.mp4")));
        Assert.False(File.Exists(Path.Combine(_mediaDir, $"{Hash}.jpg")));
        Assert.True(File.Exists(Path.Combine(_mediaDir, "otro.mp4"))); // solo lo suyo
    }

    [Fact]
    public async Task Delete_WithAFileStillOpen_HidesTheMediaForGood()
    {
        // el video recién usado de fondo puede seguir abierto (la salida o la vista previa lo
        // estaban leyendo): antes el borrado se cortaba a la mitad y el video volvía a aparecer
        var media = ReadyVideo();
        var video = Path.Combine(_mediaDir, $"{Hash}.mp4");
        await using (new FileStream(video, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var response = await _client.DeleteAsync(Url($"/api/media/{media.Id}"));

            response.EnsureSuccessStatusCode();
            Assert.Equal(0, (await GetJson("/api/media?kind=video")).GetArrayLength());
        }
        Assert.True(File.Exists(video)); // quedó trabado: se limpia después

        MediaFiles.SweepRemoved(_store, _mediaDir);

        Assert.False(File.Exists(video));
        Assert.Equal(0, (await GetJson("/api/media?kind=video")).GetArrayLength());
    }

    [Fact]
    public async Task Delete_WhileOptimizing_HidesTheMedia()
    {
        var media = _store.Create(Hash, "video", "fondo.mp4");
        _store.SetProcessing(media.Id);

        var response = await _client.DeleteAsync(Url($"/api/media/{media.Id}"));

        response.EnsureSuccessStatusCode();
        Assert.Equal(0, (await GetJson("/api/media?kind=video")).GetArrayLength());
    }

    [Fact]
    public void SweepRemoved_DeletesOnlyTheFilesOfRemovedMedia()
    {
        const string Kept = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";
        var removed = ReadyVideo();
        _store.Remove(removed.Id);
        var kept = _store.Create(Kept, "video", "otro.mp4");
        _store.SetReady(kept.Id, $"{Kept}.mp4");
        File.WriteAllText(Path.Combine(_mediaDir, $"{Kept}.mp4"), "video");

        MediaFiles.SweepRemoved(_store, _mediaDir);

        Assert.Empty(Directory.GetFiles(_mediaDir, $"{Hash}.*"));
        Assert.True(File.Exists(Path.Combine(_mediaDir, $"{Kept}.mp4")));
    }

    [Fact]
    public async Task Delete_MediaOnAir_IsRejected()
    {
        var media = ReadyVideo();
        _projection.SetBackground($"/media/{Hash}.mp4", "video");

        var response = await _client.DeleteAsync(Url($"/api/media/{media.Id}"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(File.Exists(Path.Combine(_mediaDir, $"{Hash}.mp4")));
        Assert.Equal(1, (await GetJson("/api/media?kind=video")).GetArrayLength());
    }

    [Fact]
    public async Task BackgroundToggle_RemovesAndBringsBackTheSameBackground()
    {
        var media = ReadyVideo();
        (await _client.PostAsync(Url("/api/projection/background"), Json(new { mediaId = media.Id }))).EnsureSuccessStatusCode();

        (await _client.PostAsync(Url("/api/projection/background/toggle"), null)).EnsureSuccessStatusCode();
        Assert.Null(_projection.State.BackgroundUrl);

        (await _client.PostAsync(Url("/api/projection/background/toggle"), null)).EnsureSuccessStatusCode();
        Assert.Equal($"/media/{Hash}.mp4", _projection.State.BackgroundUrl);
        Assert.Equal("video", _projection.State.BackgroundKind);
    }

    [Fact]
    public async Task BackgroundToggle_DoesNotBringBackADeletedMedia()
    {
        var media = ReadyVideo();
        (await _client.PostAsync(Url("/api/projection/background"), Json(new { mediaId = media.Id }))).EnsureSuccessStatusCode();
        (await _client.PostAsync(Url("/api/projection/background/toggle"), null)).EnsureSuccessStatusCode();
        (await _client.DeleteAsync(Url($"/api/media/{media.Id}"))).EnsureSuccessStatusCode();

        (await _client.PostAsync(Url("/api/projection/background/toggle"), null)).EnsureSuccessStatusCode();

        Assert.Null(_projection.State.BackgroundUrl); // el archivo ya no está: no se proyecta un fondo roto
    }

    [Fact]
    public async Task Delete_Unknown_IsNotFound()
    {
        var response = await _client.DeleteAsync(Url("/api/media/no-existe"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Upload_AfterDelete_BringsTheMediaBack()
    {
        (await Upload("foto.png", "contenido")).EnsureSuccessStatusCode();
        var id = (await GetJson("/api/media?kind=image"))[0].GetProperty("id").GetString();
        (await _client.DeleteAsync(Url($"/api/media/{id}"))).EnsureSuccessStatusCode();
        Assert.Empty(Directory.GetFiles(_mediaDir));

        (await Upload("foto.png", "contenido")).EnsureSuccessStatusCode();

        var list = await GetJson("/api/media?kind=image");
        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal("pending", list[0].GetProperty("status").GetString());
        Assert.Single(Directory.GetFiles(_mediaDir, "*.orig.png")); // el original espera a la cola
    }

    [Fact]
    public async Task Folders_CrudReorderAndAssign()
    {
        var media = ReadyVideo();
        var a = JsonSerializer.Deserialize<JsonElement>(await (await _client.PostAsync(
            Url("/api/media/folders"), Json(new { name = "  Alabanza " }))).Content.ReadAsStringAsync());
        var b = JsonSerializer.Deserialize<JsonElement>(await (await _client.PostAsync(
            Url("/api/media/folders"), Json(new { name = "Navidad" }))).Content.ReadAsStringAsync());
        var aId = a.GetProperty("id").GetString()!;
        var bId = b.GetProperty("id").GetString()!;
        Assert.Equal("Alabanza", a.GetProperty("name").GetString()); // sin espacios sobrantes

        (await _client.PutAsync(Url($"/api/media/folders/{bId}"), Json(new { name = "Navidad 2026" }))).EnsureSuccessStatusCode();
        (await _client.PostAsync(Url("/api/media/folders/reorder"), Json(new { ids = new[] { bId, aId } }))).EnsureSuccessStatusCode();
        (await _client.PutAsync(Url($"/api/media/{media.Id}/folder"), Json(new { folderId = bId }))).EnsureSuccessStatusCode();

        var folders = await GetJson("/api/media/folders");
        Assert.Equal(["Navidad 2026", "Alabanza"], folders.EnumerateArray().Select(f => f.GetProperty("name").GetString()));
        Assert.Equal(bId, (await GetJson("/api/media?kind=video"))[0].GetProperty("folderId").GetString());

        (await _client.DeleteAsync(Url($"/api/media/folders/{bId}"))).EnsureSuccessStatusCode();
        Assert.Equal(1, (await GetJson("/api/media/folders")).GetArrayLength());
        var freed = (await GetJson("/api/media?kind=video"))[0];
        Assert.Equal(JsonValueKind.Null, freed.GetProperty("folderId").ValueKind); // el video sigue, sin carpeta
    }

    [Fact]
    public async Task Folders_BlankOrHugeName_IsRejected()
    {
        var blank = await _client.PostAsync(Url("/api/media/folders"), Json(new { name = "   " }));
        var huge = await _client.PostAsync(Url("/api/media/folders"), Json(new { name = new string('x', 200) }));

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, huge.StatusCode);
        Assert.Equal(0, (await GetJson("/api/media/folders")).GetArrayLength());
    }

    [Fact]
    public async Task Upload_BiggerThanTheDefaultFormLimit_IsAccepted()
    {
        // un video del celular supera fácil los 128 MB que ASP.NET admite por defecto en un formulario
        var big = new ByteArrayContent(new byte[140_000_000]);
        var form = new MultipartFormDataContent { { big, "files", "grande.mp4" } };

        var response = await _client.PostAsync(Url("/api/media/upload"), form);

        response.EnsureSuccessStatusCode();
        Assert.Equal(1, (await GetJson("/api/media?kind=video")).GetArrayLength());
    }

    [Fact]
    public async Task Upload_IntoFolder_AssignsIt()
    {
        var folder = _store.CreateFolder("Fondos");

        (await Upload("foto.png", "contenido", folder.Id)).EnsureSuccessStatusCode();

        Assert.Equal(folder.Id, (await GetJson("/api/media?kind=image"))[0].GetProperty("folderId").GetString());
    }

    [Fact]
    public async Task Background_CountsAUse_OnlyWhenItChanges()
    {
        var media = ReadyVideo();

        await _client.PostAsync(Url("/api/projection/background"), Json(new { mediaId = media.Id }));
        await _client.PostAsync(Url("/api/projection/background"), Json(new { mediaId = (string?)null }));
        await Task.Delay(400);
        Assert.Equal(0, (await GetJson("/api/media?kind=video"))[0].GetProperty("uses").GetInt32()); // solo se probó

        await _client.PostAsync(Url("/api/projection/background"), Json(new { mediaId = media.Id }));
        await Task.Delay(400);

        var listed = (await GetJson("/api/media?kind=video"))[0];
        Assert.Equal(1, listed.GetProperty("uses").GetInt32());
        Assert.NotEmpty(listed.GetProperty("createdAt").GetString()!);
    }

    [Fact]
    public async Task Move_TakesSeveralAtOnce_WithASingleNotice()
    {
        var one = _store.Create("aa01", "image", "a.png");
        var two = _store.Create("aa02", "image", "b.png");
        var other = _store.Create("aa03", "image", "c.png");
        var folder = _store.CreateFolder("Fondos");
        var notices = 0;
        _store.Changed += _ => notices++;

        (await _client.PostAsync(Url("/api/media/move"), Json(new { ids = new[] { one.Id, two.Id }, folderId = folder.Id }))).EnsureSuccessStatusCode();

        Assert.Equal(1, notices);
        Assert.Equal(folder.Id, _store.Get(one.Id)!.FolderId);
        Assert.Equal(folder.Id, _store.Get(two.Id)!.FolderId);
        Assert.Null(_store.Get(other.Id)!.FolderId);
        var unknown = await _client.PostAsync(Url("/api/media/move"), Json(new { ids = new[] { one.Id }, folderId = "nada" }));
        var empty = await _client.PostAsync(Url("/api/media/move"), Json(new { }));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
    }

    private async Task GoLive(string id, bool refresh = false) =>
        (await _client.PostAsync(Url("/api/projection/live"), Json(new
        {
            id, title = "t", kind = "song", slides = new[] { new { text = "a" } }, index = 0, refresh,
        }))).EnsureSuccessStatusCode();

    [Fact]
    public async Task SongBackground_GoesOnWhenTheSongGoesLive_AndRespectsWhatTheOperatorPicksAfter()
    {
        ReadyVideo();
        (await _client.PutAsync(Url("/api/songs/s1/background"), Json(new { hash = Hash }))).EnsureSuccessStatusCode();
        Assert.Equal(Hash, (await GetJson("/api/songs/s1/background")).GetProperty("hash").GetString());

        await GoLive("s1");
        Assert.Equal($"/media/{Hash}.mp4", _projection.State.BackgroundUrl);
        Assert.Equal("a", _projection.State.Slides[0].Text);

        _projection.SetBackground("/media/otro.webp", "image"); // elegido a mano con la canción al aire
        await GoLive("s1");
        await GoLive("s1", refresh: true);
        Assert.Equal("/media/otro.webp", _projection.State.BackgroundUrl);

        await GoLive("s2"); // sin fondo propio: no toca lo que hay
        Assert.Equal("/media/otro.webp", _projection.State.BackgroundUrl);
        await GoLive("s1");
        Assert.Equal($"/media/{Hash}.mp4", _projection.State.BackgroundUrl);
    }

    [Fact]
    public async Task SongBackground_CanBeRemoved_AndNeverPutsADeletedVideo()
    {
        var media = ReadyVideo();
        var unknown = await _client.PutAsync(Url("/api/songs/s1/background"), Json(new { hash = "nada" }));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        (await _client.PutAsync(Url("/api/songs/s1/background"), Json(new { hash = Hash }))).EnsureSuccessStatusCode();
        (await _client.DeleteAsync(Url($"/api/media/{media.Id}"))).EnsureSuccessStatusCode();
        await GoLive("s1");
        Assert.Null(_projection.State.BackgroundUrl);

        (await _client.PutAsync(Url("/api/songs/s1/background"), Json(new { hash = (string?)null }))).EnsureSuccessStatusCode();
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await GetJson("/api/songs/s1/background")).GetProperty("hash").ValueKind);
    }

    [Fact]
    public async Task Tags_AreSavedAndListed_AndBadOnesRejected()
    {
        var media = ReadyVideo();

        (await _client.PutAsync(Url($"/api/media/{media.Id}/tags"), Json(new { tags = new[] { "rápido" } }))).EnsureSuccessStatusCode();
        Assert.Equal("rápido", (await GetJson("/api/media?kind=video"))[0].GetProperty("tags").GetString());

        var huge = await _client.PutAsync(Url($"/api/media/{media.Id}/tags"), Json(new { tags = new[] { new string('x', 200) } }));
        var none = await _client.PutAsync(Url($"/api/media/{media.Id}/tags"), Json(new { }));
        var missing = await _client.PutAsync(Url("/api/media/nada/tags"), Json(new { tags = new[] { "lento" } }));
        Assert.Equal(HttpStatusCode.BadRequest, huge.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
