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
    public void PortZero_IsReplacedByRealPort()
    {
        Assert.NotEqual(0, _server.BaseUri.Port);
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
