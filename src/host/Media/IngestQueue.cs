using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Media;

/// <summary>
/// Cola de optimización en segundo plano. Nunca convierte mientras haya
/// proyección activa (regla del producto: FFmpeg no compite con la salida).
/// </summary>
public sealed class IngestQueue(
    MediaStore store,
    Func<bool> projectionActive,
    Func<MediaRecord, Task<string>> convert) : IDisposable
{
    private readonly SemaphoreSlim _signal = new(1);
    private readonly CancellationTokenSource _cts = new();

    public void Start()
    {
        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    await _signal.WaitAsync(TimeSpan.FromSeconds(5), _cts.Token);
                    await ProcessPendingAsync();
                }
                catch (OperationCanceledException)
                {
                }
            }
        }, _cts.Token);
    }

    public void Poke() => _signal.Release();

    public async Task ProcessPendingAsync()
    {
        while (!projectionActive() && store.NextPending() is { } media)
        {
            store.SetProcessing(media.Id);
            try
            {
                var file = await convert(media);
                store.SetReady(media.Id, file);
            }
            catch (Exception ex)
            {
                store.SetError(media.Id, ex.Message);
            }
        }
    }

    public void Dispose() => _cts.Cancel();
}
