using RenuevoPresenter.Host.Server;

namespace RenuevoPresenter.Host.Tests.Server;

public class AppServerTests : IAsyncLifetime
{
    private string _wwwroot = null!;
    private AppServer _server = null!;
    private readonly HttpClient _client = new();

    public async Task InitializeAsync()
    {
        _wwwroot = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_wwwroot);
        await File.WriteAllTextAsync(Path.Combine(_wwwroot, "index.html"), "<html><body>renuevo-ui</body></html>");
        _server = await AppServer.StartAsync(_wwwroot, port: 0);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _server.DisposeAsync();
        Directory.Delete(_wwwroot, recursive: true);
    }

    [Fact]
    public async Task Healthz_RespondsOk()
    {
        var response = await _client.GetStringAsync(new Uri(_server.BaseUri, "/healthz"));
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task Root_ServesIndexHtml()
    {
        var html = await _client.GetStringAsync(_server.BaseUri);
        Assert.Contains("renuevo-ui", html);
    }

    [Fact]
    public async Task SpaRoute_FallsBackToIndexHtml()
    {
        var html = await _client.GetStringAsync(new Uri(_server.BaseUri, "/operator"));
        Assert.Contains("renuevo-ui", html);
    }

    [Fact]
    public async Task Dispose_WithAnOpenWebSocket_FinishesQuickly()
    {
        // Reporte del dueño (2026-12-17): al cerrar la app había que esperar un rato para volver
        // a abrirla. Las salidas y los celulares dejan sockets abiertos y el servidor esperaba
        // hasta 30 s a que se cerraran solos.
        var server = await AppServer.StartAsync(_wwwroot, port: 0, new RenuevoPresenter.Host.Projection.ProjectionService());
        using var ws = new System.Net.WebSockets.ClientWebSocket();
        await ws.ConnectAsync(new Uri($"ws://{server.BaseUri.Authority}/ws"), CancellationToken.None);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        await server.DisposeAsync();

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(4), $"tardó {clock.Elapsed.TotalSeconds:0.0} s");
    }

    [Fact]
    public void PortZero_IsReplacedByRealPort()
    {
        Assert.NotEqual(0, _server.BaseUri.Port);
    }

    [Fact]
    public async Task SystemInfo_GivesTheAddressByComputerName()
    {
        // la IP puede cambiar en la misma red (el router la reasigna); el nombre de la compu no:
        // OBS en otra compu queda conectado aunque cambie la IP o se actualice la app
        var auth = new AppServer.AuthOptions(() => null, _ => { });
        await using var server = await AppServer.StartAsync(_wwwroot, port: 0, auth: auth);
        var info = System.Text.Json.JsonDocument.Parse(
            await _client.GetStringAsync(new Uri(server.BaseUri, "/api/system/info"))).RootElement;

        Assert.Equal($"http://{Environment.MachineName.ToLowerInvariant()}:{server.BaseUri.Port}",
            info.GetProperty("hostUrl").GetString());
    }

    [Fact]
    public async Task SystemRestart_InvokesCallback()
    {
        var restarted = false;
        var auth = new AppServer.AuthOptions(() => null, _ => { }, Restart: () => restarted = true);
        await using var server = await AppServer.StartAsync(_wwwroot, port: 0, auth: auth);
        var response = await _client.PostAsync(new Uri(server.BaseUri, "/api/system/restart"), content: null);
        response.EnsureSuccessStatusCode();
        Assert.True(restarted);
    }
}
