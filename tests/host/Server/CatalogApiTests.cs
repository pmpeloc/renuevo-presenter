using System.Net;
using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Server;

namespace RenuevoPresenter.Host.Tests.Server;

public class CatalogApiTests : IAsyncLifetime
{
    private string _root = null!;
    private AppServer _server = null!;
    private Database _db = null!;
    private readonly HttpClient _client = new();

    public async Task InitializeAsync()
    {
        _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "index.html"), "<html></html>");
        _db = new Database(Path.Combine(_root, "test.db"));
        _server = await AppServer.StartAsync(_root, port: 0,
            projection: new ProjectionService(), songs: new SongStore(_db), service: new ServiceStore(_db));
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _server.DisposeAsync();
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private async Task<JsonElement> PostJson(string path, object body)
    {
        var response = await _client.PostAsync(new Uri(_server.BaseUri, path),
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();
        var text = await response.Content.ReadAsStringAsync();
        return text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text);
    }

    private async Task<JsonElement> GetJson(string path)
        => JsonSerializer.Deserialize<JsonElement>(await _client.GetStringAsync(new Uri(_server.BaseUri, path)));

    [Fact]
    public async Task Songs_CrudRoundtrip()
    {
        var created = await PostJson("/api/songs", new { title = "Sublime gracia", lyrics = "uno\n\ndos" });
        var id = created.GetProperty("id").GetString()!;

        var list = await GetJson("/api/songs?query=sublime");
        Assert.Equal(1, list.GetArrayLength());

        var song = await GetJson($"/api/songs/{id}");
        Assert.Equal("uno\n\ndos", song.GetProperty("lyrics").GetString());

        var update = await _client.PutAsync(new Uri(_server.BaseUri, $"/api/songs/{id}"),
            new StringContent(JsonSerializer.Serialize(new { title = "Nuevo", lyrics = "tres" }), Encoding.UTF8, "application/json"));
        update.EnsureSuccessStatusCode();
        Assert.Equal("Nuevo", (await GetJson($"/api/songs/{id}")).GetProperty("title").GetString());

        (await _client.DeleteAsync(new Uri(_server.BaseUri, $"/api/songs/{id}"))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(new Uri(_server.BaseUri, $"/api/songs/{id}"))).StatusCode);
    }

    [Fact]
    public async Task Songs_EmptyTitle_IsRejected()
    {
        var response = await _client.PostAsync(new Uri(_server.BaseUri, "/api/songs"),
            new StringContent(JsonSerializer.Serialize(new { title = "  ", lyrics = "x" }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Service_AddResolvesSongTitle_ReorderAndClear()
    {
        var song = await PostJson("/api/songs", new { title = "Canción real", lyrics = "x" });
        var songId = song.GetProperty("id").GetString()!;

        var a = await PostJson("/api/service", new { kind = "song", refId = songId, title = "ignorado" });
        Assert.Equal("Canción real", a.GetProperty("title").GetString());
        var b = await PostJson("/api/service", new { kind = "pptx", refId = (string?)null, title = "Anuncios.pptx" });

        await PostJson("/api/service/reorder", new { ids = new[] { b.GetProperty("id").GetString(), a.GetProperty("id").GetString() } });
        var list = await GetJson("/api/service");
        Assert.Equal("Anuncios.pptx", list[0].GetProperty("title").GetString());

        await PostJson("/api/service/clear", new { });
        Assert.Equal(0, (await GetJson("/api/service")).GetArrayLength());
    }
}
