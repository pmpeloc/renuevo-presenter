using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Server;

public sealed class AppServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    public Uri BaseUri { get; }

    private AppServer(WebApplication app, Uri baseUri)
    {
        _app = app;
        BaseUri = baseUri;
    }

    public sealed record MediaOptions(
        MediaStore Store,
        Media.IngestQueue Queue,
        string MediaDir,
        Action<bool> SetHevcSupported,
        Media.MediaConverter? Converter = null,
        TimeSpan? UseAfter = null);

    public sealed record PptxOptions(Pptx.PowerPointController Controller, string PptxDir);

    public sealed record AuthOptions(
        Func<string?> GetCode, Action<string> SetCode,
        Func<string>? GetVersion = null, Func<string?>? GetReadyUpdate = null,
        Func<(string? PublicDevice, string? StageDevice)>? GetDisplayAssignment = null,
        Action<string?, string?>? SetDisplayAssignment = null,
        Func<(string? Url, bool KeySet)>? GetSupabase = null,
        Action<string, string>? SetSupabase = null,
        Action? Restart = null,
        Func<Update.UpdateStatus>? GetUpdate = null, Action? CheckUpdate = null);

    public static async Task<AppServer> StartAsync(
        string wwwroot, int port,
        ProjectionService? projection = null, SongStore? songs = null, ServiceStore? service = null,
        BibleStore? bibles = null, Database? db = null, MediaOptions? media = null, PptxOptions? pptx = null,
        AuthOptions? auth = null, Sync.SyncEngine? sync = null, string? decksDir = null,
        Deliveries.DeliveryService? deliveries = null, Telemetry.ResourceMonitor? monitor = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = wwwroot });
        builder.Logging.ClearProviders();
        // con auth configurado se escucha en la LAN (remoto y editor); sin auth, solo local
        builder.WebHost.UseUrls(auth is null ? $"http://127.0.0.1:{port}" : $"http://0.0.0.0:{port}");
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = null);
        // sin esto los formularios cortan a los 128 MB y un video grande falla con 500
        builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(
            form => form.MultipartBodyLengthLimit = long.MaxValue);

        var app = builder.Build();
        if (auth is not null)
        {
            MapAuth(app, auth);
        }
        if (monitor is not null)
        {
            MapTelemetry(app, monitor);
        }
        app.MapGet("/healthz", () => "ok");

        var hub = new Hub();
        if (projection is not null)
        {
            MapProjection(app, projection, hub, media);
        }
        if (songs is not null)
        {
            MapSongs(app, songs, hub);
        }
        if (service is not null)
        {
            MapService(app, service, songs, hub);
        }
        if (bibles is not null)
        {
            MapBibles(app, bibles);
        }
        if (songs is not null && db is not null)
        {
            MapImport(app, songs, db);
        }
        if (media is not null && projection is not null)
        {
            MapMedia(app, media, projection, hub);
        }
        if (pptx is not null && projection is not null && service is not null)
        {
            MapPptx(app, pptx, projection, service);
        }
        if (decksDir is not null && projection is not null && service is not null)
        {
            MapDecks(app, decksDir, projection, service, deliveries);
        }
        if (deliveries is not null)
        {
            MapDeliveries(app, deliveries, hub);
        }
        if (sync is not null)
        {
            MapSync(app, sync, hub);
        }

        // Los assets de Vite llevan hash en el nombre; el resto (index.html)
        // debe revalidarse siempre o tras una actualización se ve la UI vieja.
        var uiFiles = new StaticFileOptions
        {
            OnPrepareResponse = ctx =>
            {
                var immutable = ctx.Context.Request.Path.StartsWithSegments("/assets");
                ctx.Context.Response.Headers.CacheControl = immutable
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";
            },
        };
        app.UseDefaultFiles();
        app.UseStaticFiles(uiFiles);
        app.MapFallbackToFile("index.html", uiFiles);

        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.First();
        return new AppServer(app, new Uri(address.Replace("0.0.0.0", "127.0.0.1")));
    }

    private sealed record TelemetryRequest(string? Kind, double? Ms, int? Dropped, int? Frames);

    // Lo que el operador espera que responda al instante; subir, importar o exportar tarda y está bien.
    private static readonly string[] QuickPaths = ["/api/projection", "/api/songs", "/api/service", "/api/bibles"];

    // Monitor de recursos: anota los pedidos lentos y recibe lo que miden las páginas de esta compu.
    private static void MapTelemetry(WebApplication app, Telemetry.ResourceMonitor monitor)
    {
        app.Use(async (context, next) =>
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            await next();
            var path = context.Request.Path;
            var ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (ms >= Telemetry.ResourceMonitor.StallMs && QuickPaths.Any(quick => path.StartsWithSegments(quick)))
            {
                monitor.Stall("pedido", ms, path);
            }
        });
        app.MapPost("/api/telemetry", (TelemetryRequest request, HttpContext context) =>
        {
            if (context.Connection.RemoteIpAddress is { } remote && !System.Net.IPAddress.IsLoopback(remote))
            {
                return Results.Unauthorized(); // el celular o la compu de OBS no cuentan: no es esta máquina
            }
            return monitor.FromPage(request.Kind, request.Ms, request.Dropped, request.Frames)
                ? Results.Ok() : Results.BadRequest("invalid telemetry");
        });
        app.MapGet("/api/telemetry", () =>
        {
            var session = monitor.Snapshot();
            return new { now = monitor.Now, session.Cores, session.TotalMb, session.StallCount, stalls = session.Stalls.TakeLast(5).Reverse() };
        });
    }

    // Solo interfaces con puerta de enlace: son las alcanzables desde el wifi real.
    // Deja afuera adaptadores virtuales (WSL, Hyper-V) y direcciones APIPA 169.254.*.
    private static string[] LanUrls(int port)
    {
        var up = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
            .ToArray();
        var withGateway = up.Where(nic => nic.GetIPProperties().GatewayAddresses.Count > 0).ToArray();
        return (withGateway.Length > 0 ? withGateway : up)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Select(address => address.Address)
            .Where(ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                && !System.Net.IPAddress.IsLoopback(ip)
                && !ip.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            .Select(ip => $"http://{ip}:{port}")
            .ToArray();
    }

    private sealed record AuthRequest(string Code);
    private sealed record ChurchCodeRequest(string Code);
    private sealed record DisplayAssignRequest(string? PublicDevice, string? StageDevice);
    private sealed record SupabaseRequest(string Url, string AnonKey);

    private static void MapAuth(WebApplication app, AuthOptions auth)
    {
        app.Use(async (context, next) =>
        {
            var cookie = context.Request.Cookies[AccessGate.CookieName];
            if (!AccessGate.IsAllowed(context.Connection.RemoteIpAddress, context.Request.Path, cookie, auth.GetCode()))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            await next();
        });

        app.MapPost("/api/auth", (AuthRequest request, HttpContext context) =>
        {
            if (auth.GetCode() is { Length: > 0 } code && request.Code == code)
            {
                context.Response.Cookies.Append(AccessGate.CookieName, code, new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(5),
                    SameSite = SameSiteMode.Lax,
                });
                return Results.Ok();
            }
            return Results.Unauthorized();
        });

        app.MapGet("/api/system/info", (HttpContext context) => new
        {
            churchCodeSet = !string.IsNullOrEmpty(auth.GetCode()),
            version = auth.GetVersion?.Invoke() ?? "dev",
            updateReady = auth.GetReadyUpdate?.Invoke(),
            supabaseUrl = auth.GetSupabase?.Invoke().Url,
            supabaseKeySet = auth.GetSupabase?.Invoke().KeySet ?? false,
            lanUrls = LanUrls(context.Request.Host.Port ?? 80),
            // por nombre de la compu: sigue andando aunque el router le cambie la IP en la misma red
            hostUrl = $"http://{Environment.MachineName.ToLowerInvariant()}:{context.Request.Host.Port ?? 80}",
        });

        if (auth.GetDisplayAssignment is not null && auth.SetDisplayAssignment is not null)
        {
            app.MapGet("/api/system/displays", () =>
            {
                var (publicDevice, stageDevice) = auth.GetDisplayAssignment();
                return new
                {
                    displays = Screen.AllScreens.Select(screen => new
                    {
                        device = screen.DeviceName,
                        width = screen.Bounds.Width,
                        height = screen.Bounds.Height,
                        primary = screen.Primary,
                    }),
                    publicDevice,
                    stageDevice,
                };
            });
            // asignación de monitores: solo desde el equipo local; se aplica al reiniciar
            app.MapPost("/api/system/displays", (DisplayAssignRequest request, HttpContext context) =>
            {
                if (context.Connection.RemoteIpAddress is { } remote && !System.Net.IPAddress.IsLoopback(remote))
                {
                    return Results.Unauthorized();
                }
                auth.SetDisplayAssignment(
                    string.IsNullOrEmpty(request.PublicDevice) ? null : request.PublicDevice,
                    string.IsNullOrEmpty(request.StageDevice) ? null : request.StageDevice);
                return Results.Ok();
            });
        }

        if (auth.SetSupabase is not null)
        {
            // credenciales de sync: solo desde el equipo local; se aplican al reiniciar
            app.MapPost("/api/system/supabase", (SupabaseRequest request, HttpContext context) =>
            {
                if (context.Connection.RemoteIpAddress is { } remote && !System.Net.IPAddress.IsLoopback(remote))
                {
                    return Results.Unauthorized();
                }
                if (string.IsNullOrWhiteSpace(request.Url) || string.IsNullOrWhiteSpace(request.AnonKey))
                {
                    return Results.BadRequest("url y anonKey requeridos");
                }
                auth.SetSupabase(request.Url.Trim().TrimEnd('/'), request.AnonKey.Trim());
                return Results.Ok();
            });
        }

        // el código solo se define/cambia desde el equipo local
        if (auth.GetUpdate is not null && auth.CheckUpdate is not null)
        {
            app.MapGet("/api/system/update", () => auth.GetUpdate());
            app.MapPost("/api/system/update/check", (HttpContext context) =>
            {
                if (context.Connection.RemoteIpAddress is { } remote && !System.Net.IPAddress.IsLoopback(remote))
                {
                    return Results.Unauthorized();
                }
                auth.CheckUpdate();
                return Results.Ok();
            });
        }

        if (auth.Restart is not null)
        {
            app.MapPost("/api/system/restart", (HttpContext context) =>
            {
                if (context.Connection.RemoteIpAddress is { } remote && !System.Net.IPAddress.IsLoopback(remote))
                {
                    return Results.Unauthorized();
                }
                auth.Restart();
                return Results.Ok();
            });
        }

        app.MapPost("/api/system/church-code", (ChurchCodeRequest request, HttpContext context) =>
        {
            if (context.Connection.RemoteIpAddress is { } remote && !System.Net.IPAddress.IsLoopback(remote))
            {
                return Results.Unauthorized();
            }
            if (string.IsNullOrWhiteSpace(request.Code))
            {
                return Results.BadRequest("code required");
            }
            auth.SetCode(request.Code.Trim());
            return Results.Ok();
        });
    }

    /// <summary>Difusión de sobres JSON a todas las conexiones WebSocket.</summary>
    private sealed class Hub
    {
        private readonly Lock _lock = new();
        private readonly List<Channel<string>> _clients = [];

        public void Broadcast(object envelope)
        {
            var payload = JsonSerializer.Serialize(envelope, JsonSerializerOptions.Web);
            lock (_lock)
            {
                foreach (var client in _clients)
                {
                    client.Writer.TryWrite(payload);
                }
            }
        }

        public Channel<string> Connect(object initialEnvelope)
        {
            var channel = Channel.CreateUnbounded<string>();
            channel.Writer.TryWrite(JsonSerializer.Serialize(initialEnvelope, JsonSerializerOptions.Web));
            lock (_lock)
            {
                _clients.Add(channel);
            }
            return channel;
        }

        public void Disconnect(Channel<string> channel)
        {
            lock (_lock)
            {
                _clients.Remove(channel);
            }
        }
    }

    private sealed record SlideRequest(string Text, string? Reference);
    private sealed record VideoPositionRequest(double Time, double Duration);
    private sealed record VideoSeekRequest(double Time);
    private sealed record LiveRequest(string? Id, string Title, string Kind, List<SlideRequest> Slides, int? Index, bool Refresh = false);
    private sealed record IndexRequest(int Index);
    private sealed record ToggleRequest(bool On);
    private sealed record SongRequest(string Title, string Lyrics);
    private sealed record ServiceAddRequest(string Kind, string? RefId, string? Title);
    private sealed record ReorderRequest(List<string> Ids);

    private static void MapProjection(WebApplication app, ProjectionService projection, Hub hub, MediaOptions? media)
    {
        projection.Changed += state => hub.Broadcast(new { type = "projection", state });

        app.MapPost("/api/projection/live", (LiveRequest request) =>
        {
            // solo al entrar la canción: si después el operador elige otro fondo a mano, queda el suyo
            var entering = request is { Kind: "song", Id: not null, Refresh: false } && projection.State.ItemId != request.Id;
            projection.SetLive(new LiveItem(request.Title, request.Kind,
                request.Slides.Select(s => new SlideData(s.Text, s.Reference)).ToList(), request.Id),
                request.Index ?? 0, request.Refresh);
            if (entering && media?.Store.SongBackground(request.Id!) is { } hash
                && media.Store.GetByHash(hash) is { Status: "ready", File: { } file } record
                && File.Exists(Path.Combine(media.MediaDir, file))) // en esta compu lo pudieron eliminar
            {
                ShowBackground(media, projection, hub, record, file);
            }
            return Results.Ok();
        });
        app.MapPost("/api/projection/next", () => { projection.Next(); return Results.Ok(); });
        app.MapPost("/api/projection/prev", () => { projection.Prev(); return Results.Ok(); });
        app.MapPost("/api/projection/goto", (IndexRequest request) => { projection.GoTo(request.Index); return Results.Ok(); });
        app.MapPost("/api/projection/black", (ToggleRequest request) => { projection.SetBlack(request.On); return Results.Ok(); });
        app.MapPost("/api/projection/outputs", (ToggleRequest request) => { projection.SetOutputs(request.On); return Results.Ok(); });
        app.MapPost("/api/projection/clear", (ToggleRequest request) => { projection.SetClear(request.On); return Results.Ok(); });
        app.MapPost("/api/projection/display", (DisplaySettings display) => { projection.SetDisplay(display); return Results.Ok(); });

        // Posición del video de fondo: la salida la reporta, el operador la muestra
        // y puede buscar (scrubbing); pasa por el hub sin tocar el estado.
        app.MapPost("/api/projection/video-position", (VideoPositionRequest request) =>
        {
            hub.Broadcast(new { type = "videoPos", time = request.Time, duration = request.Duration });
            return Results.Ok();
        });
        app.MapPost("/api/projection/video-seek", (VideoSeekRequest request) =>
        {
            hub.Broadcast(new { type = "videoSeek", time = request.Time, nonce = Guid.NewGuid().ToString("N") });
            return Results.Ok();
        });

        app.UseWebSockets();
        app.Map("/ws", async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await PumpAsync(socket, hub, new { type = "projection", state = projection.State }, context.RequestAborted);
        });
    }

    private static void ShowBackground(MediaOptions media, ProjectionService projection, Hub hub, MediaRecord record, string file)
    {
        var url = $"/media/{file}";
        if (projection.State.BackgroundUrl != url)
        {
            // "más usados": cuenta si se quedó en pantalla, no si se lo tocó para probar
            _ = Task.Delay(media.UseAfter ?? TimeSpan.FromMinutes(1)).ContinueWith(_ =>
            {
                if (projection.State.BackgroundUrl == url)
                {
                    media.Store.RecordUse(record.Hash, DateOnly.FromDateTime(DateTime.Now));
                }
            }, TaskScheduler.Default);
        }
        projection.SetBackground(url, record.Kind);
        // Videos de antes de que existiera la copia chica (o bajados de la otra compu): se
        // arma la primera vez que se usan, en segundo plano; al terminar se avisa a la
        // vista previa del operador. El hash puede venir de la nube: solo hex.
        if (record.Kind == "video" && media.Converter is { } converter && IsHex(record.Hash))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    if (await converter.EnsurePreviewAsync(record.Hash))
                    {
                        hub.Broadcast(new { type = "media", id = record.Id });
                    }
                }
                catch (Exception)
                {
                    // sin copia chica el operador ve la miniatura fija, como siempre
                }
            });
        }
    }

    private static void MapSongs(WebApplication app, SongStore songs, Hub hub)
    {
        songs.Changed += id => hub.Broadcast(new { type = "songs", id });

        app.MapGet("/api/songs", (string? query) => songs.List(query));
        app.MapGet("/api/songs/{id}", (string id) =>
            songs.Get(id) is { } song ? Results.Ok(song) : Results.NotFound());
        app.MapPost("/api/songs", (SongRequest request) =>
            string.IsNullOrWhiteSpace(request.Title)
                ? Results.BadRequest("title required")
                : Results.Ok(songs.Create(request.Title.Trim(), request.Lyrics)));
        app.MapPut("/api/songs/{id}", (string id, SongRequest request) =>
        {
            if (string.IsNullOrWhiteSpace(request.Title))
            {
                return Results.BadRequest("title required");
            }
            songs.Update(id, request.Title.Trim(), request.Lyrics);
            return Results.Ok();
        });
        app.MapDelete("/api/songs/{id}", (string id) => { songs.Delete(id); return Results.Ok(); });
    }

    private static void MapService(WebApplication app, ServiceStore service, SongStore? songs, Hub hub)
    {
        service.Changed += () => hub.Broadcast(new { type = "service" });

        app.MapGet("/api/service", () => service.List());
        app.MapPost("/api/service", (ServiceAddRequest request) =>
        {
            var title = request.Title;
            if (request.Kind == "song" && request.RefId is not null && songs?.Get(request.RefId) is { } song)
            {
                title = song.Title;
            }
            return string.IsNullOrWhiteSpace(title)
                ? Results.BadRequest("title required")
                : Results.Ok(service.Add(request.Kind, request.RefId, title));
        });
        app.MapDelete("/api/service/{id}", (string id) => { service.Remove(id); return Results.Ok(); });
        app.MapPost("/api/service/clear", () => { service.Clear(); return Results.Ok(); });
        app.MapPost("/api/service/reorder", (ReorderRequest request) => { service.Reorder(request.Ids); return Results.Ok(); });
    }

    private sealed record FreeShowImportRequest(string Directory);
    private sealed record BibleImportRequest(string Path, string Code, string Name);

    private static void MapBibles(WebApplication app, BibleStore bibles)
    {
        app.MapGet("/api/bibles", () => bibles.Versions());
        app.MapGet("/api/bibles/{code}/books", (string code) => bibles.Books(code));
        app.MapGet("/api/bibles/{code}/books/{book:int}/chapters/{chapter:int}",
            (string code, int book, int chapter) => bibles.Verses(code, book, chapter));
        app.MapGet("/api/bibles/{code}/search", (string code, string q) => bibles.Search(code, q));
    }

    private static void MapImport(WebApplication app, SongStore songs, Database db)
    {
        app.MapPost("/api/import/freeshow", (FreeShowImportRequest request) =>
            !Directory.Exists(request.Directory)
                ? Results.BadRequest("directory not found")
                : Results.Ok(Import.FreeShowImporter.ImportDirectory(request.Directory, songs)));
        app.MapPost("/api/import/bible", (BibleImportRequest request) =>
        {
            if (!File.Exists(request.Path))
            {
                return Results.BadRequest("file not found");
            }
            var verses = Import.BibleImporter.Import(db, request.Path, request.Code, request.Name);
            return Results.Ok(new { verses });
        });
    }

    private sealed record BackgroundRequest(string? MediaId);
    private sealed record HevcRequest(bool Supported);
    private sealed record PptxLiveRequest(string Hash, string Title, int? Index);
    private const string TitleFile = Pptx.PptxLibrary.TitleFile;

    // Los ids de pptx y decks son hashes: solo hex, así un id nunca sale de su carpeta.
    private static bool IsHex(string value) => value.Length > 0 && value.All(char.IsAsciiHexDigit);

    // Al borrar una presentación, sus ítems del servicio quedarían apuntando a nada.
    private static void RemoveFromService(ServiceStore service, string refId)
    {
        foreach (var item in service.List().Where(i => i.RefId == refId).ToList())
        {
            service.Remove(item.Id);
        }
    }

    private static void MapPptx(WebApplication app, PptxOptions pptx, ProjectionService projection, ServiceStore service)
    {
        Directory.CreateDirectory(pptx.PptxDir);
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = "/pptx",
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(pptx.PptxDir),
        });

        app.MapPost("/api/pptx/upload", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            var file = form.Files.FirstOrDefault();
            if (file is null || !file.FileName.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest("se espera un archivo .pptx");
            }
            var temp = Path.Combine(pptx.PptxDir, $"upload-{Guid.NewGuid():N}.pptx");
            await using (var target = File.Create(temp))
            {
                await file.CopyToAsync(target);
            }
            var title = Path.GetFileName(file.FileName);
            var (hash, count) = await Pptx.PptxLibrary.ImportAsync(pptx.PptxDir, temp, title,
                (path, stillsDir) => pptx.Controller.ExportStillsAsync(path, stillsDir));
            service.Add("pptx", hash, title);
            return Results.Ok(new { hash, count });
        });

        // Todos los pptx guardados en esta compu (estén o no en el servicio), el más nuevo primero.
        app.MapGet("/api/pptx", () => new DirectoryInfo(pptx.PptxDir).GetDirectories()
            .Where(dir => File.Exists(Path.Combine(pptx.PptxDir, $"{dir.Name}.pptx")))
            .OrderByDescending(dir => dir.CreationTimeUtc)
            .Select(dir =>
            {
                var titlePath = Path.Combine(dir.FullName, TitleFile);
                if (!File.Exists(titlePath)
                    && service.List().FirstOrDefault(i => i.Kind == "pptx" && i.RefId == dir.Name) is { } item)
                {
                    // subido antes de que existiera esta lista: su nombre solo está en el servicio
                    File.WriteAllText(titlePath, item.Title);
                }
                return new
                {
                    hash = dir.Name,
                    title = File.Exists(titlePath) ? File.ReadAllText(titlePath) : $"Presentación {dir.Name[..Math.Min(6, dir.Name.Length)]}",
                    count = dir.GetFiles("*.png").Length,
                };
            }));

        app.MapDelete("/api/pptx/{hash}", (string hash) =>
        {
            var file = Path.Combine(pptx.PptxDir, $"{hash}.pptx");
            if (!IsHex(hash) || !File.Exists(file))
            {
                return Results.NotFound();
            }
            if (projection.State.ItemId == $"pptx:{hash}")
            {
                return Results.Conflict("pptx on air"); // lo que está al aire no se borra
            }
            try
            {
                Pptx.PptxLibrary.Delete(pptx.PptxDir, hash);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Results.Conflict("pptx in use"); // PowerPoint todavía lo tiene abierto
            }
            RemoveFromService(service, hash);
            return Results.Ok();
        });

        app.MapGet("/api/pptx/{hash}", (string hash) =>
        {
            var stillsDir = Path.Combine(pptx.PptxDir, hash);
            if (!Directory.Exists(stillsDir))
            {
                return Results.NotFound();
            }
            var count = Directory.GetFiles(stillsDir, "*.png").Length;
            return Results.Ok(new
            {
                hash,
                stills = Enumerable.Range(1, count).Select(i => $"/pptx/{hash}/{i}.png").ToArray(),
            });
        });

        app.MapPost("/api/projection/pptx", (PptxLiveRequest request) =>
        {
            var stillsDir = Path.Combine(pptx.PptxDir, request.Hash);
            if (!Directory.Exists(stillsDir))
            {
                return Results.NotFound();
            }
            var count = Directory.GetFiles(stillsDir, "*.png").Length;
            var slides = Enumerable.Range(1, count)
                .Select(i => new SlideData("", null, $"/pptx/{request.Hash}/{i}.png"))
                .ToList();
            projection.SetLive(new LiveItem(request.Title, "pptx", slides, $"pptx:{request.Hash}"), request.Index ?? 0);
            return Results.Ok();
        });
    }

    private sealed record DeckMeta(string Title, string Entry, List<string> Notes);
    private sealed record DeckLiveRequest(string Id, int? Index);

    // Ruta relativa segura dentro del deck, con '/' como separador; null si sale del deck.
    private static string? SafeDeckPath(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        return parts.Any(p => p is "" or "." or ".." || p.Contains(':')) ? null : string.Join('/', parts);
    }

    // Presentaciones HTML (carpeta autocontenida). Se copian por contenido (snapshot):
    // reimportar una versión editada crea otro deck y no muta lo que está en vivo.
    private static void MapDecks(WebApplication app, string decksDir, ProjectionService projection, ServiceStore service,
        Deliveries.DeliveryService? deliveries)
    {
        Directory.CreateDirectory(decksDir);
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = "/decks",
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(decksDir),
        });

        app.MapPost("/api/decks/upload", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            var files = new SortedDictionary<string, IFormFile>(StringComparer.Ordinal);
            foreach (var file in form.Files)
            {
                if (SafeDeckPath(file.FileName) is not { } path)
                {
                    return Results.BadRequest($"ruta inválida: {file.FileName}");
                }
                files[path] = file;
            }
            var entry = SafeDeckPath(form["entry"].ToString());
            if (entry is null || !files.ContainsKey(entry) || !entry.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest("falta el html de la presentación");
            }
            var notes = JsonSerializer.Deserialize<List<string>>(form["notes"].ToString()) ?? [];
            if (notes.Count == 0)
            {
                return Results.BadRequest("la presentación no tiene diapositivas");
            }
            var title = form["title"].ToString() is { Length: > 0 } t ? t : Path.GetFileNameWithoutExtension(entry);
            // viene de una entrega del sitio: entra al servicio según su fecha, no ahora
            var delivery = form["delivery"].ToString();
            var deliveryVersion = int.TryParse(form["deliveryVersion"].ToString(), out var v) ? v : 0;
            if (delivery != "" && deliveries?.IsPending(delivery, deliveryVersion) != true)
            {
                return Results.Conflict("esa presentación ya cambió");
            }

            using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            foreach (var (path, file) in files)
            {
                hash.AppendData(System.Text.Encoding.UTF8.GetBytes(path + "\0"));
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer);
                hash.AppendData(buffer.GetBuffer(), 0, (int)buffer.Length);
            }
            var id = Convert.ToHexStringLower(hash.GetHashAndReset());
            var deckDir = Path.Combine(decksDir, id);
            if (!Directory.Exists(deckDir))
            {
                var temp = Path.Combine(decksDir, $"upload-{Guid.NewGuid():N}");
                foreach (var (path, file) in files)
                {
                    var target = Path.Combine(temp, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    await using var output = File.Create(target);
                    await file.CopyToAsync(output);
                }
                await File.WriteAllTextAsync(Path.Combine(temp, "deck.json"),
                    JsonSerializer.Serialize(new DeckMeta(title, entry, notes), JsonSerializerOptions.Web));
                Directory.Move(temp, deckDir);
            }
            else
            {
                // mismos archivos: los apuntes los extrae la UI y pueden venir mejores (p. ej. con formato)
                var temp = Path.Combine(deckDir, $"deck-{Guid.NewGuid():N}.tmp");
                await File.WriteAllTextAsync(temp,
                    JsonSerializer.Serialize(new DeckMeta(title, entry, notes), JsonSerializerOptions.Web));
                File.Move(temp, Path.Combine(deckDir, "deck.json"), overwrite: true);
            }
            if (delivery != "")
            {
                deliveries!.Imported(delivery, deliveryVersion, "html", id, notes.Count);
            }
            else
            {
                service.Add("html", id, title);
            }
            return Results.Ok(new { id, count = notes.Count });
        });

        // Todas las presentaciones HTML guardadas en esta compu (estén o no en el servicio), la más nueva primero.
        app.MapGet("/api/decks", () => new DirectoryInfo(decksDir).GetDirectories()
            .Select(dir => (dir, meta: Path.Combine(dir.FullName, "deck.json")))
            .Where(d => File.Exists(d.meta))
            .OrderByDescending(d => d.dir.CreationTimeUtc)
            .Select(d =>
            {
                var meta = JsonSerializer.Deserialize<DeckMeta>(File.ReadAllText(d.meta), JsonSerializerOptions.Web)!;
                return new { id = d.dir.Name, title = meta.Title, count = meta.Notes.Count };
            }));

        app.MapDelete("/api/decks/{id}", (string id) =>
        {
            var deckDir = Path.Combine(decksDir, id);
            if (!IsHex(id) || !File.Exists(Path.Combine(deckDir, "deck.json")))
            {
                return Results.NotFound();
            }
            if (projection.State.ItemId == $"deck:{id}")
            {
                return Results.Conflict("deck on air"); // lo que está al aire no se borra
            }
            Directory.Delete(deckDir, recursive: true);
            RemoveFromService(service, id);
            return Results.Ok();
        });

        app.MapPost("/api/projection/deck", async (DeckLiveRequest request) =>
        {
            var metaPath = SafeDeckPath(request.Id) is null ? null : Path.Combine(decksDir, request.Id, "deck.json");
            if (metaPath is null || !File.Exists(metaPath))
            {
                return Results.NotFound();
            }
            var meta = JsonSerializer.Deserialize<DeckMeta>(await File.ReadAllTextAsync(metaPath), JsonSerializerOptions.Web)!;
            projection.SetLive(new LiveItem(meta.Title, "html", meta.Notes.Select(n => new SlideData(n)).ToList(),
                $"deck:{request.Id}", $"/decks/{request.Id}/{meta.Entry}"), request.Index ?? 0);
            return Results.Ok();
        });
    }

    private sealed record DeliveryFailedRequest(string Message);

    // Presentaciones enviadas desde elrenuevo.ar: la ventana del operador importa los .zip y muestra los avisos.
    private static void MapDeliveries(WebApplication app, Deliveries.DeliveryService deliveries, Hub hub)
    {
        deliveries.Changed += () => hub.Broadcast(new { type = "deliveries" });

        app.MapGet("/api/deliveries", () => new
        {
            pending = deliveries.Pending(),
            notices = deliveries.Notices(),
            replaced = deliveries.Replaced(),
        });
        app.MapPost("/api/deliveries/check", () => { deliveries.Poke(); return Results.Ok(); });
        app.MapPost("/api/deliveries/notices/{id}/dismiss", (string id) => { deliveries.Dismiss(id); return Results.Ok(); });
        // siempre como descarga: es HTML ajeno y acá solo se lee para importarlo
        app.MapGet("/api/deliveries/{id}/{version:int}/files/{**path}", (string id, int version, string path) =>
            deliveries.PendingFile(id, version, path) is { } file
                ? Results.File(file, "application/octet-stream", Path.GetFileName(file))
                : Results.NotFound());
        app.MapPost("/api/deliveries/{id}/{version:int}/failed", (string id, int version, DeliveryFailedRequest request) =>
        {
            deliveries.Failed(id, version, request.Message);
            return Results.Ok();
        });
    }

    private static readonly string[] VideoExtensions = [".mp4", ".mov", ".avi", ".mkv", ".webm", ".m4v", ".wmv"];
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"];

    private sealed record FolderRequest(string? Name);
    private sealed record MediaFolderRequest(string? FolderId);
    private sealed record MediaMoveRequest(string?[]? Ids, string? FolderId);
    private sealed record MediaTagsRequest(string?[]? Tags);
    private sealed record SongBackgroundRequest(string? Hash);

    private static string? FolderName(string? name) =>
        name?.Trim() is { Length: > 0 and <= 60 } trimmed ? trimmed : null;

    private static void MapMedia(WebApplication app, MediaOptions media, ProjectionService projection, Hub hub)
    {
        media.Store.Changed += id => hub.Broadcast(new { type = "media", id });
        if (media.Converter is not null)
        {
            var lastSent = new System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>();
            media.Converter.Progress += (id, progress) =>
            {
                var now = DateTime.UtcNow;
                if (progress >= 1 || !lastSent.TryGetValue(id, out var last) || (now - last).TotalMilliseconds > 400)
                {
                    lastSent[id] = now;
                    hub.Broadcast(new { type = "mediaProgress", id, progress });
                }
            };
        }

        Directory.CreateDirectory(media.MediaDir);
        Media.MediaFiles.SweepRemoved(media.Store, media.MediaDir);
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = "/media",
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(media.MediaDir),
        });

        app.MapGet("/api/media", (string kind) => media.Store.List(kind));

        app.MapPost("/api/media/upload", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            var accepted = 0;
            var rejected = new List<string>();
            var folderId = form["folderId"].FirstOrDefault() is { Length: > 0 } requested
                && media.Store.ListFolders().Any(f => f.Id == requested) ? requested : null;
            foreach (var file in form.Files)
            {
                var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                var kind = VideoExtensions.Contains(extension) ? "video"
                    : ImageExtensions.Contains(extension) ? "image" : null;
                if (kind is null)
                {
                    rejected.Add(file.FileName);
                    continue;
                }
                var temp = Path.Combine(media.MediaDir, $"upload-{Guid.NewGuid():N}{extension}");
                await using (var target = File.Create(temp))
                {
                    await file.CopyToAsync(target);
                }
                string hash;
                await using (var source = File.OpenRead(temp))
                {
                    hash = Convert.ToHexStringLower(
                        await System.Security.Cryptography.SHA256.HashDataAsync(source));
                }
                var existing = media.Store.GetByHash(hash);
                if (existing is { Removed: false })
                {
                    File.Delete(temp); // ya estaba: no se reprocesa
                }
                else
                {
                    File.Move(temp, Path.Combine(media.MediaDir, $"{hash}.orig{extension}"), overwrite: true);
                    if (existing is null)
                    {
                        existing = media.Store.Create(hash, kind, file.FileName);
                    }
                    else
                    {
                        media.Store.Revive(existing.Id); // lo habían eliminado de esta compu: vuelve
                    }
                }
                // subido con una carpeta abierta: queda ahí (también si ya existía)
                if (folderId is not null)
                {
                    media.Store.SetFolder(existing.Id, folderId);
                }
                accepted++;
            }
            media.Queue.Poke();
            return Results.Ok(new { accepted, rejected });
        });

        // Eliminar: solo en esta computadora. La nube y la otra compu no se tocan;
        // la fila queda como lápida para que la sync no lo vuelva a descargar.
        // Primero la lápida y después los archivos: si uno sigue abierto (el fondo recién usado,
        // FFmpeg optimizándolo) el medio igual desaparece para siempre y el archivo se limpia
        // después. Antes el borrado se cortaba a la mitad y el video volvía a aparecer.
        app.MapDelete("/api/media/{id}", (string id) =>
        {
            var record = media.Store.Get(id);
            if (record is null)
            {
                return Results.NotFound();
            }
            // nada de lo que está al aire se borra
            if (record.File is not null && projection.State.BackgroundUrl == $"/media/{record.File}")
            {
                return Results.Conflict("media in use");
            }
            media.Store.Remove(id);
            Media.MediaFiles.Delete(media.MediaDir, record.Hash);
            return Results.Ok();
        });

        // Carpetas: organizan videos e imágenes y se sincronizan entre las compus.
        app.MapGet("/api/media/folders", () => media.Store.ListFolders());
        app.MapPost("/api/media/folders", (FolderRequest request) =>
            FolderName(request.Name) is { } name ? Results.Ok(media.Store.CreateFolder(name)) : Results.BadRequest("invalid name"));
        app.MapPut("/api/media/folders/{id}", (string id, FolderRequest request) =>
        {
            if (FolderName(request.Name) is not { } name)
            {
                return Results.BadRequest("invalid name");
            }
            media.Store.RenameFolder(id, name);
            return Results.Ok();
        });
        app.MapDelete("/api/media/folders/{id}", (string id) => { media.Store.DeleteFolder(id); return Results.Ok(); });
        app.MapPost("/api/media/folders/reorder", (ReorderRequest request) => { media.Store.ReorderFolders(request.Ids); return Results.Ok(); });
        app.MapPut("/api/media/{id}/folder", (string id, MediaFolderRequest request) =>
        {
            if (request.FolderId is not null && media.Store.ListFolders().All(f => f.Id != request.FolderId))
            {
                return Results.BadRequest("unknown folder");
            }
            media.Store.SetFolder(id, request.FolderId);
            return Results.Ok();
        });

        // Varios juntos, desde la ventana Ordenar.
        app.MapPost("/api/media/move", (MediaMoveRequest request) =>
        {
            if (request.Ids is not { Length: > 0 and <= 5000 } ids || ids.Contains(null)
                || (request.FolderId is not null && media.Store.ListFolders().All(f => f.Id != request.FolderId)))
            {
                return Results.BadRequest("invalid move");
            }
            media.Store.SetFolder(ids!, request.FolderId);
            return Results.Ok();
        });

        // Etiquetas ("rápido", "lento"): también se sincronizan entre las compus.
        app.MapPut("/api/media/{id}/tags", (string id, MediaTagsRequest request) =>
        {
            if (request.Tags is not { Length: <= 10 } tags || tags.Any(t => t is null or { Length: > 30 }))
            {
                return Results.BadRequest("invalid tags");
            }
            if (media.Store.Get(id) is null)
            {
                return Results.NotFound();
            }
            media.Store.SetTags(id, tags!);
            return Results.Ok();
        });

        app.MapPost("/api/projection/background", (BackgroundRequest request) =>
        {
            if (request.MediaId is null)
            {
                projection.SetBackground(null, null);
                return Results.Ok();
            }
            var record = media.Store.Get(request.MediaId);
            if (record is not { Status: "ready", File: { } file })
            {
                return Results.BadRequest("media not ready");
            }
            ShowBackground(media, projection, hub, record, file);
            return Results.Ok();
        });

        // Fondo propio de una canción: se pone solo cuando la canción sale en vivo.
        app.MapGet("/api/songs/{id}/background", (string id) => new { hash = media.Store.SongBackground(id) });
        app.MapPut("/api/songs/{id}/background", (string id, SongBackgroundRequest request) =>
        {
            if (request.Hash is { } hash && media.Store.GetByHash(hash) is null)
            {
                return Results.BadRequest("unknown media");
            }
            media.Store.SetSongBackground(id, request.Hash);
            return Results.Ok();
        });

        // Atajo de teclado: saca el fondo y, apretado de nuevo, vuelve a poner el mismo.
        app.MapPost("/api/projection/background/toggle", () =>
        {
            projection.ToggleBackground(url => File.Exists(Path.Combine(media.MediaDir, Path.GetFileName(url))));
            return Results.Ok();
        });

        app.MapPost("/api/system/hevc", (HevcRequest request) =>
        {
            media.SetHevcSupported(request.Supported);
            return Results.Ok();
        });
    }

    private sealed record ResolveRequest(string Id, bool KeepMine);

    private static void MapSync(WebApplication app, Sync.SyncEngine sync, Hub hub)
    {
        sync.StatusChanged += status => hub.Broadcast(new { type = "sync", status });

        app.MapGet("/api/sync/status", () => sync.Status);
        app.MapGet("/api/sync/conflicts", () => sync.Conflicts());
        app.MapPost("/api/sync/resolve", async (ResolveRequest request) =>
        {
            await sync.ResolveConflictAsync(request.Id, request.KeepMine);
            sync.Poke();
            return Results.Ok();
        });
        app.MapPost("/api/sync/now", () => { sync.Poke(); return Results.Ok(); });
    }

    private static async Task PumpAsync(WebSocket socket, Hub hub, object initialEnvelope, CancellationToken aborted)
    {
        var channel = hub.Connect(initialEnvelope);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        _ = Task.Run(async () =>
        {
            var buffer = new byte[1024];
            try
            {
                while (true)
                {
                    var result = await socket.ReceiveAsync(buffer, cts.Token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }
                }
            }
            catch
            {
                // desconexión abrupta del cliente: solo termina el bombeo
            }
            cts.Cancel();
        }, CancellationToken.None);

        try
        {
            await foreach (var payload in channel.Reader.ReadAllAsync(cts.Token))
            {
                await socket.SendAsync(System.Text.Encoding.UTF8.GetBytes(payload),
                    WebSocketMessageType.Text, endOfMessage: true, cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            hub.Disconnect(channel);
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Las salidas y los celulares dejan sockets abiertos: sin tope, el cierre esperaba 30 s
        // y la app no se podía volver a abrir mientras tanto. A los 2 s se cortan.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await _app.StopAsync(timeout.Token);
        await _app.DisposeAsync();
    }
}
