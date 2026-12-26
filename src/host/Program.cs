using RenuevoPresenter.Host.Config;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Deliveries;
using RenuevoPresenter.Host.Displays;
using RenuevoPresenter.Host.Media;
using RenuevoPresenter.Host.Pptx;
using RenuevoPresenter.Host.Sync;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Server;
using RenuevoPresenter.Host.Setlists;
using RenuevoPresenter.Host.Telemetry;
using RenuevoPresenter.Host.Videos;
using RenuevoPresenter.Host.Windows;
using Microsoft.Web.WebView2.Core;

namespace RenuevoPresenter.Host;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Velopack primero: maneja los hooks de instalación/actualización y
        // puede terminar el proceso durante un install/update.
        Velopack.VelopackApp.Build().Run();

        // Una sola instancia: si ya hay una abierta, se trae al frente y listo.
        // --server-only (E2E) queda exento: corre en otro puerto y sin ventanas.
        using var instanceMutex = new Mutex(initiallyOwned: true, "RenuevoPresenter.SingleInstance", out var isFirstInstance);
        // Si la ventana del operador ya no está, la otra instancia se está cerrando: se espera a
        // que termine y se abre (antes no pasaba nada y había que volver a probar después de un rato).
        if (!isFirstInstance && !args.Contains("--server-only")
            && !((args.Contains("--restarted") || !OperatorWindowExists()) && WaitForPreviousInstance(instanceMutex)))
        {
            FocusExistingInstance();
            return;
        }

        ApplicationConfiguration.Initialize();

        var config = LocalConfig.Load();
        var updater = new Update.AppUpdater(config.UpdateUrl);
        _ = updater.RunStartupUpdateAsync(); // el splash sigue su avance por updater.Phase
        updater.Start();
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
        var pptxDir = Path.GetFullPath(Environment.GetEnvironmentVariable("RENUEVO_PPTX") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "pptx"));
        var pptxController = PowerPointController.IsAvailable() ? new PowerPointController() : null;
        var pptxOptions = pptxController is null ? null : new AppServer.PptxOptions(pptxController, pptxDir);
        var decksDir = Path.GetFullPath(Environment.GetEnvironmentVariable("RENUEVO_DECKS") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "decks"));

        // Sync Supabase: solo con credenciales configuradas; sin ellas, todo sigue local.
        SyncEngine? sync = null;
        Func<string, string, Task>? sendTelemetry = null;
        if (config.Cloud() is { } cloud && Environment.GetEnvironmentVariable("RENUEVO_NO_SYNC") is null)
        {
            var transport = new SupabaseTransport(cloud.Url, cloud.AnonKey, () => config.ChurchCode);
            sendTelemetry = transport.SetSettingAsync;
            sync = new SyncEngine(db, songs, mediaOptions.Store, transport, mediaOptions.MediaDir, bibles,
                () => projection.State.Display, display => projection.SetDisplay(display));
            songs.Changed += _ => sync.Poke();
            mediaOptions.Store.Changed += _ => sync.Poke();
            var lastDisplay = projection.State.Display;
            projection.Changed += state =>
            {
                if (!Equals(state.Display, lastDisplay))
                {
                    lastDisplay = state.Display;
                    sync.Poke();
                }
            };
        }
        // Sin código de iglesia no hay nada para compartir: arranca recién cuando lo escriben.
        var syncStarted = false;
        void StartSync()
        {
            if (sync is null || string.IsNullOrEmpty(config.ChurchCode))
            {
                return;
            }
            if (!syncStarted)
            {
                syncStarted = true;
                sync.Start();
            }
            sync.PullEverything();
        }
        var auth = new AppServer.AuthOptions(
            () => config.ChurchCode,
            code =>
            {
                config.ChurchCode = code;
                config.Save();
                StartSync(); // sin reiniciar: con el código nuevo se compara todo
            },
            () => updater.CurrentVersion,
            () => updater.ReadyVersion,
            () => (config.PublicDevice, config.StageDevice),
            (publicDevice, stageDevice) =>
            {
                config.PublicDevice = publicDevice;
                config.StageDevice = stageDevice;
                config.Save();
            },
            () => (config.Cloud()?.Url, config.Cloud() is not null),
            (url, anonKey) =>
            {
                config.SupabaseUrl = url;
                config.SupabaseAnonKey = anonKey;
                config.Save();
            },
            updater.Restart,
            () => updater.Status,
            updater.CheckNow);
        // Presentaciones enviadas desde el sitio de la iglesia. RENUEVO_SITE_URL: los E2E usan un sitio de mentira.
        var siteUrl = Environment.GetEnvironmentVariable("RENUEVO_SITE_URL");
        DeliveryService? deliveries = null;
        if (siteUrl is not null || Environment.GetEnvironmentVariable("RENUEVO_NO_SYNC") is null)
        {
            var workDir = Path.GetFullPath(Environment.GetEnvironmentVariable("RENUEVO_DELIVERIES") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "deliveries"));
            deliveries = new DeliveryService(new DeliveryStore(db), new DeliveryClient(siteUrl ?? DeliveryClient.DefaultSite),
                service, projection, () => config.ChurchCode, workDir, decksDir, pptxDir,
                pptxController is null ? null : (path, stillsDir) => pptxController.ExportStillsAsync(path, stillsDir));
        }
        // Lista de canciones de la reunión, armada en Renuevo Music. RENUEVO_MUSIC_URL: las pruebas usan uno de mentira.
        var musicUrl = Environment.GetEnvironmentVariable("RENUEVO_MUSIC_URL");
        SetlistService? setlists = null;
        if (musicUrl is not null || Environment.GetEnvironmentVariable("RENUEVO_NO_SYNC") is null)
        {
            // Sin internet o con Supabase pausado no se espera para siempre a la biblioteca compartida.
            var opened = Environment.TickCount64;
            setlists = new SetlistService(db, new SetlistClient(musicUrl ?? SetlistClient.DefaultSite), songs, service,
                new DeliveryStore(db), projection,
                canCreate: () => sync is null || sync.SongsPulled || Environment.TickCount64 - opened > 120_000,
                notify: text => deliveries?.Announce(text));
            if (sync is not null)
            {
                sync.StatusChanged += _ => setlists.LibraryChanged();
            }
        }
        // Videos en loop para las próximas reuniones, publicados en Renuevo Media. RENUEVO_VIDEOS_URL: las pruebas usan uno de mentira.
        var videosUrl = Environment.GetEnvironmentVariable("RENUEVO_VIDEOS_URL");
        VideoService? videos = null;
        if (videosUrl is not null || Environment.GetEnvironmentVariable("RENUEVO_NO_SYNC") is null)
        {
            videos = new VideoService(db, new VideoClient(videosUrl ?? VideoClient.DefaultSite), mediaOptions.Store,
                projection, mediaOptions.MediaDir, notify: text => deliveries?.Announce(text));
        }
        // Monitor de recursos en segundo plano. Al cerrar sube lo medido, si hay nube configurada.
        var monitor = new ResourceMonitor(
            new TelemetryStore(
                Path.GetFullPath(Environment.GetEnvironmentVariable("RENUEVO_TELEMETRY") ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "telemetry")),
                Environment.MachineName, sendTelemetry),
            updater.CurrentVersion,
            () => DescribeProjection(projection.State, mediaOptions.Store))
        {
            DescribeSync = () => sync is null || string.IsNullOrEmpty(config.ChurchCode) ? "falta el código de iglesia o la nube"
                : $"{(sync.Status.Offline ? "SIN CONEXIÓN" : "bien")}, última {sync.Status.LastSync ?? "nunca"}, "
                    + $"sin subir {sync.Status.Pending}, solo en esta compu {mediaOptions.Store.CountLocalOnly()}"
                    + (sync.MediaProblem is { } problem ? $", {problem}" : ""),
        };
        monitor.Start();
        var server = StartServer(ResolveWwwroot(), projection, songs, service, bibles, db, mediaOptions, pptxOptions, auth, sync, decksDir, deliveries, monitor);
        mediaOptions.Queue.Start();
        deliveries?.Start();
        setlists?.Start();
        videos?.Start();
        StartSync();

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

        var operatorWindow = WebWindow.Operator(new Uri(uiBase, "/operator"), environment);
        // Las salidas siguen a los monitores en caliente (conectar/desconectar); el título del operador avisa
        // cuando falta uno. Con el monitor ausente la ventana pasa a ser chica y cerrable (ver OutputWindows).
        const string operatorTitle = "Renuevo Presenter";
        var outputs = new OutputWindows(
            new Uri(uiBase, "/"),
            environment,
            () => (config.PublicDevice, config.StageDevice),
            missing => operatorWindow.Text = missing.Count > 0
                ? $"{operatorTitle} — sin monitor para: {string.Join(", ", missing)}"
                : operatorTitle,
            // mostrar una ventana le roba el teclado al operador: se lo devolvemos
            () =>
            {
                if (operatorWindow.IsHandleCreated && operatorWindow.Visible)
                {
                    operatorWindow.BeginInvoke(() => operatorWindow.Activate());
                }
            });
        outputs.Start();
        if (SynchronizationContext.Current is { } uiThread)
        {
            monitor.WatchWindow(uiThread, () => environment.GetProcessInfos().Select(p => p.ProcessId));
        }

        // PPTX en vivo: el slideshow real de PowerPoint se posiciona sobre el monitor público
        // ACTUAL y sigue al estado (avance desde operador/remoto). Pantalla negra y Limpiar lo cierran
        // (con Limpiar queda a la vista la salida pública con el fondo que estaba).
        // Sin monitor público no se abre el slideshow: caería sobre el monitor principal y taparía
        // al operador; se cierra el que hubiera y la proyección sigue en la ventana chica.
        if (pptxController is not null)
        {
            projection.Changed += state =>
            {
                if (state.ItemKind == "pptx" && state.ItemId is { } id && !state.Black && !state.Clear && state.OutputsOn
                    && outputs.PublicBounds is { } publicBounds)
                {
                    var hash = id["pptx:".Length..];
                    _ = pptxController.ShowSlideAsync(
                        Path.Combine(pptxDir, $"{hash}.pptx"), state.SlideIndex + 1, publicBounds,
                        state.Display.MediaTransition);
                }
                else
                {
                    _ = pptxController.EndShowAsync();
                }
            };
        }

        // APAGADO libera los monitores (ventanas ocultas → Windows recupera la
        // pantalla). Con pptx en vivo, la salida pública cede el frente para que
        // el slideshow real de PowerPoint quede arriba.
        var outputsShown = true;
        projection.Changed += state =>
        {
            var reappear = state.OutputsOn && !outputsShown;
            outputsShown = state.OutputsOn;
            outputs.Apply(state.OutputsOn, publicTopMost: state.ItemKind != "pptx" || state.Clear);
            // Una ventana que vuelve a mostrarse se queda con el teclado: se lo devolvemos al
            // operador, si no los atajos dejan de responder después de restablecer la salida.
            if (reappear && operatorWindow.IsHandleCreated)
            {
                operatorWindow.BeginInvoke(() => operatorWindow.Activate());
            }
        };

        // Splash: mínimo 2 s, y además espera (acotado) el chequeo de actualización
        // de arranque — si hay versión nueva, el proceso se reinicia ya actualizado.
        // Si tarda demasiado, el operador entra igual y la actualización se aplica al cerrar.
        var splash = new SplashForm(updater.CurrentVersion);
        splash.Show();
        splash.Refresh();
        var splashStart = Environment.TickCount64;
        var splashTimer = new System.Windows.Forms.Timer { Interval = 250 };
        splashTimer.Tick += (_, _) =>
        {
            var elapsed = Environment.TickCount64 - splashStart;
            if (elapsed < 2000 || Update.AppUpdater.SplashShouldWait(updater.Phase, elapsed))
            {
                splash.SetStatus(Update.AppUpdater.StatusText(updater.Phase, updater.StartupTarget, elapsed));
                return;
            }
            splashTimer.Stop();
            updater.SplashClosed();
            operatorWindow.Show();
            splash.Close();
        };
        splashTimer.Start();

        Application.Run(new ApplicationContext(operatorWindow));
        // cerrar rápido: las salidas desaparecen ya y nada queda corriendo (FFmpeg incluido)
        outputs.CloseAll();
        mediaOptions.Queue.Dispose();
        Ffmpeg.KillAll();
        monitor.Finish(TimeSpan.FromSeconds(3)); // las ventanas ya no están: nadie espera estos segundos
        sync?.Dispose();
        deliveries?.Dispose();
        setlists?.Dispose();
        videos?.Dispose();
        pptxController?.Dispose();
        server.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    // Para el monitor: qué hay al aire, sin letras ni títulos.
    private static string DescribeProjection(ProjectionState state, MediaStore media)
    {
        var background = state.BackgroundUrl is { } url
            ? media.GetByHash(Path.GetFileNameWithoutExtension(url))?.OriginalName ?? "otro" : "ninguno";
        return $"al aire: {state.ItemKind ?? "nada"}, fondo: {background}";
    }

    private static AppServer.MediaOptions BuildMedia(Database db, LocalConfig config, ProjectionService projection)
    {
        var mediaDir = Path.GetFullPath(Environment.GetEnvironmentVariable("RENUEVO_MEDIA") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "media"));
        var store = new MediaStore(db);
        var tools = Ffmpeg.ToolsDir();
        var converter = tools is null ? null : new MediaConverter(tools, mediaDir, () => config.HevcSupported);

        var queue = new IngestQueue(store,
            convert: async media =>
            {
                if (converter is null)
                {
                    throw new InvalidOperationException("FFmpeg no disponible (tools/ffmpeg)");
                }
                var original = Directory.GetFiles(mediaDir, $"{media.Hash}.orig.*").FirstOrDefault()
                    ?? Directory.GetFiles(mediaDir, $"{media.Hash}.orig*").FirstOrDefault();
                if (original is null)
                {
                    // sin original: ya viene convertido (nube o re-encolado); solo se verifica el códec
                    return await converter.EnsurePlayableAsync(media);
                }
                var file = await converter.ConvertAsync(media, original);
                File.Delete(original);
                return file;
            },
            onRemoved: media => MediaFiles.Delete(mediaDir, media.Hash));

        // Los videos que bajan de la nube entran a la cola (ApplyRemote) y ahí se verifica su
        // códec una vez. Antes se volvían a revisar todos en cada arranque sin HEVC: en una
        // netbook quedaban "Optimizando…" y sin poder usarse, y la app se trababa (2026-12-17).

        return new AppServer.MediaOptions(store, queue, mediaDir, supported =>
        {
            if (config.HevcSupported != supported)
            {
                config.HevcSupported = supported;
                config.Save();
            }
        }, converter);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindowW(string? className, string windowName);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    // El "Reiniciar" de Ajustes lanza el proceso nuevo mientras el viejo todavía
    // se está cerrando: se espera a que suelte el mutex (y el puerto 7777).
    private static bool WaitForPreviousInstance(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(TimeSpan.FromSeconds(10));
        }
        catch (AbandonedMutexException)
        {
            return true; // el proceso anterior terminó con el mutex tomado: queda nuestro
        }
    }

    private static bool OperatorWindowExists() => FindWindowW(null, "Renuevo Presenter") != IntPtr.Zero;

    private static void FocusExistingInstance()
    {
        var hwnd = FindWindowW(null, "Renuevo Presenter");
        if (hwnd != IntPtr.Zero)
        {
            ShowWindow(hwnd, 9); // SW_RESTORE
            SetForegroundWindow(hwnd);
        }
    }

    // Puerto fijo para que la URL del remoto/editor LAN sea estable; efímero si está ocupado.
    private const int DefaultPort = 7777;

    private static AppServer StartServer(
        string wwwroot, ProjectionService projection, SongStore songs, ServiceStore service,
        BibleStore bibles, Database db, AppServer.MediaOptions media, AppServer.PptxOptions? pptx,
        AppServer.AuthOptions auth, SyncEngine? sync, string decksDir, DeliveryService? deliveries, ResourceMonitor monitor)
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("RENUEVO_PORT"), out var configured)
            ? configured
            : DefaultPort;
        try
        {
            return AppServer.StartAsync(wwwroot, port, projection, songs, service, bibles, db, media, pptx, auth, sync, decksDir, deliveries, monitor).GetAwaiter().GetResult();
        }
        catch (IOException)
        {
            return AppServer.StartAsync(wwwroot, port: 0, projection, songs, service, bibles, db, media, pptx, auth, sync, decksDir, deliveries, monitor).GetAwaiter().GetResult();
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
