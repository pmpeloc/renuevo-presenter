using Velopack;
using Velopack.Sources;

namespace RenuevoPresenter.Host.Update;

/// <summary>
/// Auto-actualización Velopack. Al abrir: chequea, descarga y se reinicia solo
/// con la versión nueva mientras se muestra el splash (así el operador nunca
/// corre una versión vieja sin saberlo). Además chequea cada hora en segundo
/// plano; eso se aplica al cerrar la app, nunca corta una sesión.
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

    /// <summary>Chequeo de arranque: si hay versión nueva, la aplica y REINICIA el
    /// proceso. La tarea completa (o falla) rápido; el splash la espera acotado.</summary>
    public async Task RunStartupUpdateAsync()
    {
        try
        {
            var manager = CreateManager();
            if (!manager.IsInstalled)
            {
                return; // corriendo desde el repo (dev)
            }
            var update = await manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(6));
            if (update is null)
            {
                return;
            }
            await manager.DownloadUpdatesAsync(update).WaitAsync(TimeSpan.FromSeconds(60));
            manager.ApplyUpdatesAndRestart(update); // termina este proceso
        }
        catch
        {
            // sin red, sin releases o descarga lenta: la app abre igual y el
            // ciclo horario lo resuelve después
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
                    if (!manager.IsInstalled || ReadyVersion is not null)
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
