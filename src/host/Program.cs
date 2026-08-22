using RenuevoPresenter.Host.Config;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Displays;
using RenuevoPresenter.Host.Media;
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
        var mediaOptions = BuildMedia(db, config, projection);
        var server = StartServer(ResolveWwwroot(), projection, songs, service, bibles, db, mediaOptions);
        mediaOptions.Queue.Start();

        // Modo para tests E2E: solo el servidor, sin ventanas.
        if (args.Contains("--server-only"))
        {
            Application.Run(new ApplicationContext());
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            return;
        }
        var uiBase = DevUiBaseOr(server.BaseUri);

        var environment = CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RenuevoPresenter", "WebView2"),
            options: new CoreWebView2EnvironmentOptions
            {
                // los fondos de video con audio arrancan solos, sin gesto del usuario
                AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required",
            })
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

    private static AppServer.MediaOptions BuildMedia(Database db, LocalConfig config, ProjectionService projection)
    {
        var mediaDir = Path.GetFullPath(Environment.GetEnvironmentVariable("RENUEVO_MEDIA") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "media"));
        var store = new MediaStore(db);
        var tools = Ffmpeg.ToolsDir();
        var converter = tools is null ? null : new MediaConverter(tools, mediaDir, () => config.HevcSupported);

        // ponytail: proyección activa = hay slide en vivo y sin pantalla negra; si algún
        // día hace falta más fino (detectar salidas conectadas), se ajusta acá.
        var queue = new IngestQueue(store,
            projectionActive: () => projection.State.SlideIndex >= 0 && !projection.State.Black,
            convert: async media =>
            {
                if (converter is null)
                {
                    throw new InvalidOperationException("FFmpeg no disponible (tools/ffmpeg)");
                }
                var original = Directory.GetFiles(mediaDir, $"{media.Hash}.orig.*").FirstOrDefault()
                    ?? Directory.GetFiles(mediaDir, $"{media.Hash}.orig*").FirstOrDefault()
                    ?? throw new FileNotFoundException("original no encontrado");
                var file = await converter.ConvertAsync(media, original);
                File.Delete(original);
                return file;
            });

        return new AppServer.MediaOptions(store, queue, mediaDir, supported =>
        {
            if (config.HevcSupported != supported)
            {
                config.HevcSupported = supported;
                config.Save();
            }
        }, converter);
    }

    // Puerto fijo para que la URL del remoto/editor LAN sea estable; efímero si está ocupado.
    private const int DefaultPort = 7777;

    private static AppServer StartServer(
        string wwwroot, ProjectionService projection, SongStore songs, ServiceStore service,
        BibleStore bibles, Database db, AppServer.MediaOptions media)
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("RENUEVO_PORT"), out var configured)
            ? configured
            : DefaultPort;
        try
        {
            return AppServer.StartAsync(wwwroot, port, projection, songs, service, bibles, db, media).GetAwaiter().GetResult();
        }
        catch (IOException)
        {
            return AppServer.StartAsync(wwwroot, port: 0, projection, songs, service, bibles, db, media).GetAwaiter().GetResult();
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
