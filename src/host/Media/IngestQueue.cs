using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Media;

/// <summary>
/// Cola de optimización en segundo plano. Corre siempre (decisión del dueño,
/// 2026-08-22): FFmpeg va con prioridad baja para no competir con la proyección.
/// </summary>
public sealed class IngestQueue(
    MediaStore store,
    Func<MediaRecord, Task<string>> convert,
    Action<MediaRecord>? onRemoved = null) : IDisposable
{
    private readonly SemaphoreSlim _signal = new(1);
    private readonly CancellationTokenSource _cts = new();

    public void Start()
    {
        RecoverInterrupted();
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

    /// <summary>
    /// Al arrancar nadie está convirtiendo: un 'processing' es de una sesión que se cerró
    /// a mitad de FFmpeg (actualización, apagado). Sin esto queda "Optimizando… 0%" para siempre.
    /// </summary>
    public void RecoverInterrupted() => store.RequeueProcessing();

    public void Poke() => _signal.Release();

    public async Task ProcessPendingAsync()
    {
        while (store.NextPending() is { } media)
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
            // lo eliminaron mientras se convertía: lo que FFmpeg terminó de escribir no queda suelto
            if (store.Get(media.Id) is null)
            {
                onRemoved?.Invoke(media);
            }
        }
    }

    public void Dispose() => _cts.Cancel();
}
