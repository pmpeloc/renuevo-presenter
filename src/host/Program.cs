using RenuevoPresenter.Host.Config;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Displays;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Server;
using RenuevoPresenter.Host.Windows;
using Microsoft.Web.WebView2.Core;

namespace RenuevoPresenter.Host;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        var config = LocalConfig.Load();
        var projection = new ProjectionService(config.Display);
        projection.Changed += state =>
        {
            if (!Equals(state.Display, config.Display))
            {
                config.Display = state.Display;
                config.Save();
            }
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Database.DefaultPath)!);
        var db = new Database(Environment.GetEnvironmentVariable("RENUEVO_DB") ?? Database.DefaultPath);
        var songs = new SongStore(db);
        var service = new ServiceStore(db);
        var bibles = new BibleStore(db);
        var server = StartServer(ResolveWwwroot(), projection, songs, service, bibles, db);

        // Modo para tests E2E: solo el servidor, sin ventanas.
        if (args.Contains("--server-only"))
        {
            Application.Run(new ApplicationContext());
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            return;
        }
        var uiBase = DevUiBaseOr(server.BaseUri);

        var environment = CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RenuevoPresenter", "WebView2"))
            .GetAwaiter().GetResult();

        var displays = Screen.AllScreens
            .Select(s => new DisplayInfo(s.DeviceName, s.Bounds, s.Primary))
            .ToList();
        var plan = MonitorAssignment.Plan(displays, config.PublicDevice, config.StageDevice);

        var operatorWindow = WebWindow.Operator(new Uri(uiBase, "/operator"), environment);
        foreach (var placement in plan.Open)
        {
            var route = placement.Role == OutputRole.Public ? "/output/public" : "/output/stage";
            var output = WebWindow.Output(new Uri(uiBase, route), environment, placement.Display.Bounds,
                title: $"Renuevo Presenter — {placement.Role}");
            output.Show();
        }
        if (plan.Missing.Count > 0)
        {
            operatorWindow.Text = $"Renuevo Presenter — sin monitor para: {string.Join(", ", plan.Missing)}";
        }

        Application.Run(operatorWindow);
        server.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    // Puerto fijo para que la URL del remoto/editor LAN sea estable; efímero si está ocupado.
    private const int DefaultPort = 7777;

    private static AppServer StartServer(
        string wwwroot, ProjectionService projection, SongStore songs, ServiceStore service, BibleStore bibles, Database db)
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("RENUEVO_PORT"), out var configured)
            ? configured
            : DefaultPort;
        try
        {
            return AppServer.StartAsync(wwwroot, port, projection, songs, service, bibles, db).GetAwaiter().GetResult();
        }
        catch (IOException)
        {
            return AppServer.StartAsync(wwwroot, port: 0, projection, songs, service, bibles, db).GetAwaiter().GetResult();
        }
    }

    // En desarrollo la UI puede servirse desde Vite (npm run dev) seteando RENUEVO_UI_DEV_URL.
    private static Uri DevUiBaseOr(Uri fallback)
    {
        var dev = Environment.GetEnvironmentVariable("RENUEVO_UI_DEV_URL");
        return dev is null ? fallback : new Uri(dev);
    }

    // Busca src/ui/dist subiendo desde el binario (repo en desarrollo); si no, wwwroot junto al exe (instalado).
    private static string ResolveWwwroot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var dist = Path.Combine(dir.FullName, "src", "ui", "dist");
            if (File.Exists(Path.Combine(dist, "index.html")))
            {
                return dist;
            }
        }
        return Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }
}
