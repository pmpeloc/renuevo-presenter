using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Server;

namespace RenuevoPresenter.Host.Tests.Server;

public class ProjectionApiTests : IAsyncLifetime
{
    private string _wwwroot = null!;
    private AppServer _server = null!;
    private ProjectionService _projection = null!;
    private readonly HttpClient _client = new();

    public async Task InitializeAsync()
    {
        _wwwroot = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_wwwroot);
        await File.WriteAllTextAsync(Path.Combine(_wwwroot, "index.html"), "<html></html>");
        _projection = new ProjectionService();
        _server = await AppServer.StartAsync(_wwwroot, port: 0, _projection);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _server.DisposeAsync();
        Directory.Delete(_wwwroot, recursive: true);
    }

    private async Task<HttpResponseMessage> PostJson(string path, object body)
        => await _client.PostAsync(new Uri(_server.BaseUri, path),
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));

    [Fact]
    public async Task LiveEndpoint_SetsItemLive()
    {
        var response = await PostJson("/api/projection/live", new
        {
            title = "Sublime gracia",
            kind = "song",
            slides = new[] { new { text = "uno" }, new { text = "dos" } },
        });

        response.EnsureSuccessStatusCode();
        Assert.Equal("Sublime gracia", _projection.State.ItemTitle);
        Assert.Equal("uno", _projection.State.CurrentText);
    }

    [Fact]
    public async Task NextEndpoint_Advances()
    {
        _projection.SetLive(new LiveItem("x", "song", [new SlideData("a"), new SlideData("b")]));
        (await PostJson("/api/projection/next", new { })).EnsureSuccessStatusCode();
        Assert.Equal(1, _projection.State.SlideIndex);
    }

    [Fact]
    public async Task WebSocket_ReceivesCurrentStateOnConnect_AndUpdatesOnChange()
    {
        using var ws = new ClientWebSocket();
        var wsUri = new UriBuilder(new Uri(_server.BaseUri, "/ws")) { Scheme = "ws" }.Uri;
        await ws.ConnectAsync(wsUri, CancellationToken.None);

        var first = JsonSerializer.Deserialize<JsonElement>(await ReceiveText(ws));
        Assert.Equal("projection", first.GetProperty("type").GetString());
        Assert.Equal(-1, first.GetProperty("state").GetProperty("slideIndex").GetInt32());

        _projection.SetLive(new LiveItem("Canción", "song", [new SlideData("hola")]));

        var second = JsonSerializer.Deserialize<JsonElement>(await ReceiveText(ws)).GetProperty("state");
        Assert.Equal("hola", second.GetProperty("currentText").GetString());
        Assert.Equal("Canción", second.GetProperty("itemTitle").GetString());
        Assert.Equal(1, second.GetProperty("slides").GetArrayLength());
    }

    private static async Task<string> ReceiveText(ClientWebSocket ws)
    {
        var buffer = new byte[64 * 1024];
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var result = await ws.ReceiveAsync(buffer, cts.Token);
        return Encoding.UTF8.GetString(buffer, 0, result.Count);
    }
}
