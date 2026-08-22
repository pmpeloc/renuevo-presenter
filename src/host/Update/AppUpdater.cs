using Velopack;
using Velopack.Sources;

namespace RenuevoPresenter.Host.Update;

/// <summary>
/// Auto-actualización Velopack: chequea al arrancar y cada hora, descarga en
/// segundo plano y aplica SOLO al reiniciar la app, nunca durante una sesión.
/// </summary>
public sealed class AppUpdater(string? updateUrlOverride)
{
    private const string GithubRepo = "https://github.com/pmpeloc/renuevo-presenter";

    /// <summary>Versión descargada y lista; se instala al cerrar la app.</summary>
    public string? ReadyVersion { get; private set; }

    public string CurrentVersion { get; } =
        typeof(AppUpdater).Assembly.GetName().Version?.ToString(3) ?? "dev";

    public void Start()
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await CheckOnceAsync();
                }
                catch
                {
                    // sin red o sin releases publicados: se reintenta en el próximo ciclo
                }
                await Task.Delay(TimeSpan.FromHours(1));
            }
        });
    }

    public async Task CheckOnceAsync()
    {
        var manager = updateUrlOverride is { Length: > 0 }
            ? new UpdateManager(updateUrlOverride)
            : new UpdateManager(new GithubSource(GithubRepo, null, prerelease: false));
        if (!manager.IsInstalled || ReadyVersion is not null)
        {
            return; // corriendo desde el repo (dev), o ya hay una lista
        }
        var update = await manager.CheckForUpdatesAsync();
        if (update is null)
        {
            return;
        }
        await manager.DownloadUpdatesAsync(update);
        manager.WaitExitThenApplyUpdates(update);
        ReadyVersion = update.TargetFullRelease.Version.ToString();
    }
}
