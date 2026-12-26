using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Media;
using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Videos;

/// <summary>
/// Trae los videos en loop preparados para las próximas reuniones y los deja en el panel de Videos.
/// Nunca proyecta nada ni toca lo que está al aire. Lo que el operador elimina no vuelve.
/// </summary>
public sealed class VideoService(
    Database db, VideoClient client, MediaStore media, ProjectionService projection, string mediaDir,
    Action<string> notify) : IDisposable
{
    private const string StateKey = "loop_videos";
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<string> _announced = []; // un aviso por video cada vez que se abre la app

    public void Start() => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(DateOnly.FromDateTime(DateTime.Now));
            }
            catch (Exception)
            {
                // base ocupada, disco lleno…: se vuelve a probar en el próximo ciclo
            }
            try
            {
                await Task.Delay(Interval, _stop.Token);
            }
            catch (OperationCanceledException)
            {
                // se está cerrando la app
            }
        }
    });

    public async Task RunOnceAsync(DateOnly today)
    {
        var videos = await client.ListAsync(_stop.Token) ?? [];
        foreach (var video in videos.Where(v => v.Date >= today).OrderBy(v => v.Date))
        {
            try
            {
                await BringAsync(video, today);
            }
            catch (Exception) when (!_stop.IsCancellationRequested)
            {
                // cortado o dañado: los demás siguen y este se vuelve a probar en el próximo ciclo
            }
        }
    }

    private async Task BringAsync(RemoteVideo video, DateOnly today)
    {
        var record = media.GetByHash(video.Sha256); // incluye lo eliminado en esta compu
        var arrived = record is null;
        if (arrived)
        {
            await client.DownloadAsync(video, mediaDir, _stop.Token);
            // de la nube: queda limpio, así esta compu no lo sube a la base compartida
            media.ApplyRemote(Guid.NewGuid().ToString("N"), video.Sha256, "video",
                $"{video.Title} · {video.Date:dd'/'MM}", $"{video.Sha256}.mp4");
            Remember(video);
        }
        DropReplaced(video);
        if (record is { Removed: true } || (!arrived && video.Date != today) || !_announced.Add(video.Sha256))
        {
            return;
        }
        notify(video.Date == today
            ? $"Para hoy: video «{video.Title}» ({video.Meeting}). Está en Videos."
            : $"Llegó el video «{video.Title}» para {video.Meeting}, {video.Date:dd'/'MM}. Está en Videos.");
    }

    // Llegó una corrección: la anterior sale, salvo que esté al aire (se saca en un ciclo siguiente).
    // Solo lo que trajo este servicio: un video que cargó el operador no se toca.
    private void DropReplaced(RemoteVideo video)
    {
        var state = Load();
        if (!state.TryGetValue(video.Id, out var hashes) || !hashes.Contains(video.Sha256))
        {
            return;
        }
        foreach (var hash in hashes.Where(h => h != video.Sha256).ToList())
        {
            if (projection.State.BackgroundUrl == $"/media/{hash}.mp4")
            {
                continue;
            }
            if (media.GetByHash(hash) is { Removed: false } old)
            {
                media.Remove(old.Id);
                MediaFiles.Delete(mediaDir, hash);
            }
            hashes.Remove(hash);
            Save(state);
        }
    }

    // --- qué trajo este servicio: id del video → huellas ---

    private void Remember(RemoteVideo video)
    {
        var state = Load();
        state[video.Id] = [.. state.GetValueOrDefault(video.Id, []), video.Sha256];
        Save(state);
    }

    private Dictionary<string, List<string>> Load()
    {
        using var command = db.Command("SELECT value FROM sync_state WHERE key = $key");
        command.Parameters.AddWithValue("$key", StateKey);
        return command.ExecuteScalar() is string json
            ? JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json) ?? []
            : [];
    }

    private void Save(Dictionary<string, List<string>> state)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "INSERT INTO sync_state (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = $value");
            command.Parameters.AddWithValue("$key", StateKey);
            command.Parameters.AddWithValue("$value", JsonSerializer.Serialize(state));
            command.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        client.Dispose();
    }
}
