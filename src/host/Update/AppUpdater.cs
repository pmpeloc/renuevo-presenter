using Velopack;
using Velopack.Sources;

namespace RenuevoPresenter.Host.Update;

public enum UpdatePhase
{
    Checking,
    Downloading,
    Done,
}

/// <summary>Cómo va la actualización, para mostrarlo en Ajustes. State: idle, checking, downloading, ready,
/// latest, failed o manual (copia sin instalador: no se puede actualizar sola).</summary>
public sealed record UpdateStatus(string State, string? Target = null, int Progress = 0, string? Problem = null);

/// <summary>
/// Auto-actualización Velopack. Al abrir: chequea, descarga y se reinicia solo
/// con la versión nueva mientras se muestra el splash (así el operador nunca
/// corre una versión vieja sin saberlo). Si la conexión es lenta y el splash
/// deja pasar al operador, la descarga sigue y se aplica al cerrar. Además
/// chequea cada hora en segundo plano; eso también se aplica al cerrar la app,
/// nunca corta una sesión.
/// </summary>
public sealed class AppUpdater(string? updateUrlOverride)
{
    private const string GithubRepo = "https://github.com/pmpeloc/renuevo-presenter";

    private static string PartsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "updates");

    // un solo chequeo o descarga a la vez: el de abrir, el de cada hora y el del botón
    private readonly SemaphoreSlim _turn = new(1, 1);

    public UpdateStatus Status { get; private set; } = new("idle");

    /// <summary>Versión descargada en segundo plano; se instala al cerrar.</summary>
    public string? ReadyVersion { get; private set; }

    public string CurrentVersion { get; } =
        typeof(AppUpdater).Assembly.GetName().Version?.ToString(3) ?? "dev";

    private UpdateManager CreateManager() => updateUrlOverride is { Length: > 0 }
        ? new UpdateManager(updateUrlOverride)
        : new UpdateManager(new GithubSource(GithubRepo, null, prerelease: false, new ResumableDownloader(PartsDir)));

    /// <summary>En qué anda el chequeo de arranque (lo mira el splash).</summary>
    public UpdatePhase Phase { get; private set; } = UpdatePhase.Checking;

    /// <summary>Versión que se está descargando al arrancar, para mostrarla en el splash.</summary>
    public string? StartupTarget { get; private set; }

    /// <summary>Lo que el splash le cuenta al operador. El chequeo de cada arranque (~4 s) no se
    /// anuncia: solo se avisa cuando de verdad hay una versión nueva bajando, o cuando el
    /// chequeo se demora (conexión lenta) y hay que explicar por qué la app todavía no abrió.</summary>
    public static string StatusText(UpdatePhase phase, string? target, long elapsedMs) => phase switch
    {
        UpdatePhase.Checking when elapsedMs >= 6_000 => "Buscando actualizaciones…",
        UpdatePhase.Downloading => $"Descargando la versión {target}…",
        _ => "",
    };

    // mientras está el splash se puede reiniciar sin cortarle nada a nadie
    private volatile bool _splashUp = true;

    /// <summary>El operador ya está adentro: una actualización que termine de bajar se aplica al cerrar.</summary>
    public void SplashClosed() => _splashUp = false;

    /// <summary>Cuánto espera el splash: lo justo para una conexión lenta, sin trabarse si no hay internet.</summary>
    public static bool SplashShouldWait(UpdatePhase phase, long elapsedMs) => phase switch
    {
        UpdatePhase.Checking => elapsedMs < 15_000,
        UpdatePhase.Downloading => elapsedMs < 180_000,
        _ => false,
    };

    /// <summary>Chequeo de arranque: si hay versión nueva y el splash sigue arriba, la
    /// aplica y REINICIA el proceso. Sin límites de tiempo propios: el chequeo contra
    /// GitHub tarda ~4 s con buena conexión y con el límite viejo de 6 s una conexión
    /// lenta lo abandonaba en cada arranque, sin avisar. Si el splash ya se cansó de
    /// esperar, la descarga sigue en segundo plano y se aplica al cerrar la app.</summary>
    public async Task RunStartupUpdateAsync()
    {
        try
        {
            await UpdateAsync();
        }
        finally
        {
            Phase = UpdatePhase.Done;
        }
    }

    /// <summary>Botón "Buscar actualización": no espera; el avance se lee en <see cref="Status"/>.</summary>
    public void CheckNow() => _ = Task.Run(UpdateAsync);

    private async Task UpdateAsync()
    {
        if (ReadyVersion is not null || !await _turn.WaitAsync(0))
        {
            return; // ya hay una lista para instalar, o ya se está buscando
        }
        try
        {
            Status = new UpdateStatus("checking");
            var manager = CreateManager();
            if (!manager.IsInstalled)
            {
                Status = new UpdateStatus("manual"); // corriendo desde el repo, o una carpeta copiada
                return;
            }
            var update = await manager.CheckForUpdatesAsync();
            if (update is null)
            {
                Status = new UpdateStatus("latest");
                return;
            }
            var target = update.TargetFullRelease.Version.ToString();
            StartupTarget = target;
            if (_splashUp)
            {
                Phase = UpdatePhase.Downloading;
            }
            Status = new UpdateStatus("downloading", target);
            await manager.DownloadUpdatesAsync(update, percent => Status = new UpdateStatus("downloading", target, percent));
            if (_splashUp)
            {
                manager.ApplyUpdatesAndRestart(update); // termina este proceso
            }
            else
            {
                manager.WaitExitThenApplyUpdates(update); // nunca corta una sesión en curso
                ReadyVersion = target;
                Status = new UpdateStatus("ready", target, 100);
            }
        }
        catch (Exception ex)
        {
            // sin red o sin releases: la app sigue igual y el ciclo horario reintenta
            Status = new UpdateStatus("failed", Status.Target, Status.Progress, Explain(ex));
        }
        finally
        {
            _turn.Release();
        }
    }

    public static string Explain(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests }
            => "Se buscó demasiadas veces seguidas. Probá de nuevo en una hora.",
        HttpRequestException or OperationCanceledException or HttpIOException => "Falló la conexión: revisá internet y probá de nuevo.",
        _ => ex.Message,
    };

    /// <summary>Reinicia la app (pedido desde Ajustes). Si hay una actualización
    /// ya descargada, Velopack la aplica en el mismo reinicio.</summary>
    public void Restart()
    {
        try
        {
            var manager = CreateManager();
            if (manager.IsInstalled && manager.UpdatePendingRestart is { } pending)
            {
                manager.ApplyUpdatesAndRestart(pending); // termina este proceso
                return;
            }
        }
        catch
        {
            // sin updater utilizable (dev o sin red): reinicio simple
        }
        System.Diagnostics.Process.Start(Environment.ProcessPath!, "--restarted");
        System.Windows.Forms.Application.Exit();
    }

    public void Start()
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromHours(1));
                await UpdateAsync();
            }
        });
    }
}
