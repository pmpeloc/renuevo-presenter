using Velopack;
using Velopack.Sources;

namespace RenuevoPresenter.Host.Update;

public enum UpdatePhase
{
    Checking,
    Downloading,
    Done,
}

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

    /// <summary>Versión descargada por el ciclo horario; se instala al cerrar.</summary>
    public string? ReadyVersion { get; private set; }

    public string CurrentVersion { get; } =
        typeof(AppUpdater).Assembly.GetName().Version?.ToString(3) ?? "dev";

    private UpdateManager CreateManager() => updateUrlOverride is { Length: > 0 }
        ? new UpdateManager(updateUrlOverride)
        : new UpdateManager(new GithubSource(GithubRepo, null, prerelease: false));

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
            var manager = CreateManager();
            if (!manager.IsInstalled)
            {
                return; // corriendo desde el repo (dev)
            }
            var update = await manager.CheckForUpdatesAsync();
            if (update is null)
            {
                return;
            }
            StartupTarget = update.TargetFullRelease.Version.ToString();
            Phase = UpdatePhase.Downloading;
            await manager.DownloadUpdatesAsync(update);
            if (_splashUp)
            {
                manager.ApplyUpdatesAndRestart(update); // termina este proceso
            }
            else
            {
                manager.WaitExitThenApplyUpdates(update); // nunca corta una sesión en curso
                ReadyVersion = StartupTarget;
            }
        }
        catch
        {
            // sin red o sin releases: la app abre igual y el ciclo horario reintenta
        }
        finally
        {
            Phase = UpdatePhase.Done;
        }
    }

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
                try
                {
                    var manager = CreateManager();
                    // con el chequeo de arranque todavía bajando no se empieza otra descarga
                    if (!manager.IsInstalled || ReadyVersion is not null || Phase != UpdatePhase.Done)
                    {
                        continue;
                    }
                    var update = await manager.CheckForUpdatesAsync();
                    if (update is null)
                    {
                        continue;
                    }
                    await manager.DownloadUpdatesAsync(update);
                    manager.WaitExitThenApplyUpdates(update);
                    ReadyVersion = update.TargetFullRelease.Version.ToString();
                }
                catch
                {
                    // reintenta en el próximo ciclo
                }
            }
        });
    }
}
