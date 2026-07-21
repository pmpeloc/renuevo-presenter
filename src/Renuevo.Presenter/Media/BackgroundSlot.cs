using System.Windows;
using System.Windows.Media;

namespace Renuevo.Presenter.Media;

public sealed class BackgroundSlot : IDisposable
{
    private bool _disposed;

    public BackgroundSlot()
    {
        Player = new MediaPlayer();
        Drawing = new VideoDrawing
        {
            Player = Player,
            Rect = new Rect(0, 0, 1920, 1080)
        };
        Brush = new DrawingBrush(Drawing) { Stretch = Stretch.UniformToFill };
        Player.MediaEnded += OnMediaEnded;
    }

    public MediaPlayer Player { get; }
    public VideoDrawing Drawing { get; }
    public DrawingBrush Brush { get; }
    internal bool IsOpen { get; private set; }
    internal bool IsPlaying { get; private set; }

    public async Task OpenAsync(Uri source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        Close();

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnOpened(object? sender, EventArgs eventArgs) => completion.TrySetResult();
        void OnFailed(object? sender, ExceptionEventArgs eventArgs) =>
            completion.TrySetException(eventArgs.ErrorException);

        Player.MediaOpened += OnOpened;
        Player.MediaFailed += OnFailed;
        using var registration = cancellationToken.Register(
            () => completion.TrySetCanceled(cancellationToken));

        try
        {
            Player.Open(source);
            await completion.Task;
            cancellationToken.ThrowIfCancellationRequested();
            IsOpen = true;
        }
        catch
        {
            Close();
            throw;
        }
        finally
        {
            Player.MediaOpened -= OnOpened;
            Player.MediaFailed -= OnFailed;
        }
    }

    internal void Play()
    {
        if (_disposed || !IsOpen)
        {
            return;
        }

        Player.Play();
        IsPlaying = true;
    }

    internal void Pause()
    {
        if (_disposed || !IsPlaying)
        {
            return;
        }

        Player.Pause();
        IsPlaying = false;
    }

    internal void SetVolume(double volume)
    {
        if (!_disposed)
        {
            Player.Volume = Math.Clamp(volume, 0, 1);
        }
    }

    internal void Close()
    {
        if (_disposed)
        {
            return;
        }

        Player.Stop();
        Player.Close();
        IsOpen = false;
        IsPlaying = false;
    }

    private void OnMediaEnded(object? sender, EventArgs eventArgs)
    {
        Player.Position = TimeSpan.Zero;
        Player.Play();
        IsPlaying = true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Player.MediaEnded -= OnMediaEnded;
        Player.Stop();
        Player.Close();
        IsOpen = false;
        IsPlaying = false;
        _disposed = true;
    }
}
