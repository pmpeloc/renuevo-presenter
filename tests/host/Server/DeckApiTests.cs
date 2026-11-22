using System.Net;
using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Server;

namespace RenuevoPresenter.Host.Tests.Server;

public class DeckApiTests : IAsyncLifetime
{
    private string _root = null!;
    private AppServer _server = null!;
    private Database _db = null!;
    private ProjectionService _projection = null!;
    private readonly HttpClient _client = new();

    public async Task InitializeAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "index.html"), "<html></html>");
        _db = new Database(Path.Combine(_root, "test.db"));
        _projection = new ProjectionService();
        _server = await AppServer.StartAsync(_root, port: 0, projection: _projection,
            service: new ServiceStore(_db), decksDir: Path.Combine(_root, "decks"));
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _server.DisposeAsync();
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private static MultipartFormDataContent Form(params (string Path, string Content)[] files) =>
        Form(["apunte uno", "apunte dos"], files);

    private static MultipartFormDataContent Form(string[] notes, params (string Path, string Content)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (path, content) in files)
        {
            form.Add(new StringContent(content), "files", path);
        }
        form.Add(new StringContent("Solas/deck.html"), "entry");
        form.Add(new StringContent("Las 5 Solas"), "title");
        form.Add(new StringContent(JsonSerializer.Serialize(notes)), "notes");
        return form;
    }

    private async Task<JsonElement> Upload()
    {
        var response = await _client.PostAsync(new Uri(_server.BaseUri, "/api/decks/upload"),
            Form(("Solas/deck.html", "<section class=slide></section>"), ("Solas/img/a.jpg", "jpg")));
        response.EnsureSuccessStatusCode();
        return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Upload_StoresFiles_ServesThem_AndAddsServiceItem()
    {
        var id = (await Upload()).GetProperty("id").GetString()!;

        var html = await _client.GetStringAsync(new Uri(_server.BaseUri, $"/decks/{id}/Solas/deck.html"));
        Assert.Contains("slide", html);
        var service = JsonSerializer.Deserialize<JsonElement>(
            await _client.GetStringAsync(new Uri(_server.BaseUri, "/api/service")));
        Assert.Equal("html", service[0].GetProperty("kind").GetString());
        Assert.Equal(id, service[0].GetProperty("refId").GetString());
        Assert.Equal("Las 5 Solas", service[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task List_ShowsEveryStoredDeck_EvenIfTheServiceWasCleared()
    {
        var id = (await Upload()).GetProperty("id").GetString()!;
        (await _client.PostAsync(new Uri(_server.BaseUri, "/api/service/clear"), null)).EnsureSuccessStatusCode();
        // restos que no son presentaciones: una carga a medias y una carpeta sin deck.json
        Directory.CreateDirectory(Path.Combine(_root, "decks", "upload-a-medias"));

        var list = JsonSerializer.Deserialize<JsonElement>(
            await _client.GetStringAsync(new Uri(_server.BaseUri, "/api/decks")));

        Assert.Equal(1, list.GetArrayLength());
        Assert.Equal(id, list[0].GetProperty("id").GetString());
        Assert.Equal("Las 5 Solas", list[0].GetProperty("title").GetString());
        Assert.Equal(2, list[0].GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Delete_RemovesTheDeck_AndItsServiceItems()
    {
        var id = (await Upload()).GetProperty("id").GetString()!;

        var response = await _client.DeleteAsync(new Uri(_server.BaseUri, $"/api/decks/{id}"));

        response.EnsureSuccessStatusCode();
        Assert.False(Directory.Exists(Path.Combine(_root, "decks", id)));
        Assert.Equal("[]", await _client.GetStringAsync(new Uri(_server.BaseUri, "/api/decks")));
        Assert.Equal("[]", await _client.GetStringAsync(new Uri(_server.BaseUri, "/api/service"))); // sin ítems rotos
    }

    [Fact]
    public async Task Delete_DeckOnAir_IsRejected()
    {
        var id = (await Upload()).GetProperty("id").GetString()!;
        (await _client.PostAsync(new Uri(_server.BaseUri, "/api/projection/deck"),
            new StringContent(JsonSerializer.Serialize(new { id }), Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();

        var response = await _client.DeleteAsync(new Uri(_server.BaseUri, $"/api/decks/{id}"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(Directory.Exists(Path.Combine(_root, "decks", id)));
    }

    [Theory]
    [InlineData("no-existe")]
    [InlineData("..")]
    [InlineData("%2E%2E")]
    [InlineData("upload-a-medias")]
    public async Task Delete_UnknownOrUnsafeId_IsRejected_AndTouchesNothing(string id)
    {
        await Upload();
        Directory.CreateDirectory(Path.Combine(_root, "decks", "upload-a-medias"));

        var response = await _client.DeleteAsync(new Uri(_server.BaseUri, $"/api/decks/{id}"));

        // 404 del endpoint, o 405 si la ruta con ".." ni siquiera llega a él
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.True(Directory.Exists(Path.Combine(_root, "decks")));
        Assert.Equal(2, Directory.GetDirectories(Path.Combine(_root, "decks")).Length);
    }

    [Fact]
    public async Task Upload_SameContentTwice_GivesSameId()
    {
        Assert.Equal((await Upload()).GetProperty("id").GetString(), (await Upload()).GetProperty("id").GetString());
    }

    // los apuntes los extrae la UI: al volver a subir la misma carpeta (p. ej. con una versión
    // que conserva el formato) se guardan los nuevos aunque los archivos sean idénticos
    [Fact]
    public async Task Upload_SameContentAgain_RefreshesTheNotes()
    {
        var id = (await Upload()).GetProperty("id").GetString()!;

        var response = await _client.PostAsync(new Uri(_server.BaseUri, "/api/decks/upload"),
            Form(["<p><strong>uno</strong></p>", "<p>dos</p>"], ("Solas/deck.html", "<section class=slide></section>"), ("Solas/img/a.jpg", "jpg")));
        response.EnsureSuccessStatusCode();
        (await _client.PostAsync(new Uri(_server.BaseUri, "/api/projection/deck"),
            new StringContent(JsonSerializer.Serialize(new { id, index = 0 }), Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();

        Assert.Equal("<p><strong>uno</strong></p>", _projection.State.CurrentText);
    }

    [Theory]
    [InlineData("../evil.html")]
    [InlineData("Solas/../../evil.html")]
    [InlineData("C:/evil.html")]
    public async Task Upload_RejectsPathsOutsideTheDeck(string path)
    {
        var response = await _client.PostAsync(new Uri(_server.BaseUri, "/api/decks/upload"),
            Form(("Solas/deck.html", "x"), (path, "evil")));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(File.Exists(Path.Combine(_root, "evil.html")));
    }

    [Fact]
    public async Task ProjectDeck_SetsHtmlItemLive_WithNotesAsSlides()
    {
        var id = (await Upload()).GetProperty("id").GetString()!;

        var response = await _client.PostAsync(new Uri(_server.BaseUri, "/api/projection/deck"),
            new StringContent(JsonSerializer.Serialize(new { id, index = 1 }), Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();

        var state = _projection.State;
        Assert.Equal("html", state.ItemKind);
        Assert.Equal($"deck:{id}", state.ItemId);
        Assert.Equal($"/decks/{id}/Solas/deck.html", state.ItemUrl);
        Assert.Equal(2, state.SlideCount);
        Assert.Equal("apunte dos", state.CurrentText);
    }

    [Fact]
    public async Task ProjectDeck_UnknownId_IsNotFound()
    {
        var response = await _client.PostAsync(new Uri(_server.BaseUri, "/api/projection/deck"),
            new StringContent("""{"id":"nope","index":0}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
