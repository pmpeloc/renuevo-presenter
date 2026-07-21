using System.Windows;
using System.Windows.Media;

namespace Renuevo.Presenter.Media;

public sealed class BackgroundSlot : IDisposable
{
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private CancellationTokenSource? _openingCancellation;
    private EventHandler? _openingMediaOpened;
    private EventHandler<ExceptionEventArgs>? _openingMediaFailed;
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
    internal event EventHandler<ExceptionEventArgs>? PlaybackFailed;
    internal bool IsOpen { get; private set; }
    internal bool IsPlaying { get; private set; }
    internal Uri? Source { get; private set; }
    internal TimeSpan Position
    {
        get => Player.Position;
        set
        {
            if (!_disposed && IsOpen)
            {
                Player.Position = value;
            }
        }
    }

    public async Task OpenAsync(Uri source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        Close();

        var openingCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetimeCancellation.Token);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completionLock = new object();
        EventHandler onOpened = (sender, eventArgs) =>
        {
            lock (completionLock)
            {
                if (completion.Task.IsCompleted)
                {
                    return;
                }

                Source = source;
                IsOpen = true;
                completion.TrySetResult();
            }
        };
        EventHandler<ExceptionEventArgs> onFailed = (sender, eventArgs) =>
        {
            lock (completionLock)
            {
                completion.TrySetException(eventArgs.ErrorException);
            }
        };

        _openingCancellation = openingCancellation;
        _openingMediaOpened = onOpened;
        _openingMediaFailed = onFailed;
        Player.MediaOpened += onOpened;
        Player.MediaFailed += onFailed;
        Player.MediaFailed += OnPlaybackMediaFailed;
        var registration = openingCancellation.Token.Register(() =>
        {
            lock (completionLock)
            {
                completion.TrySetCanceled(openingCancellation.Token);
            }
        });

        try
        {
            Player.Open(source);
            await completion.Task;
            openingCancellation.Token.ThrowIfCancellationRequested();
        }
        catch
        {
            if (ReferenceEquals(_openingCancellation, openingCancellation))
            {
                Close();
            }

            throw;
        }
        finally
        {
            registration.Dispose();
            Player.MediaOpened -= onOpened;
            Player.MediaFailed -= onFailed;
            if (ReferenceEquals(_openingCancellation, openingCancellation))
            {
                _openingCancellation = null;
                _openingMediaOpened = null;
                _openingMediaFailed = null;
            }

            openingCancellation.Dispose();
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

        IsPlaying = false;
        Player.Pause();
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

        IsOpen = false;
        IsPlaying = false;
        Source = null;
        CancelOpening();
        Player.MediaFailed -= OnPlaybackMediaFailed;
        Player.Stop();
        Player.Close();
    }

    private void OnPlaybackMediaFailed(object? sender, ExceptionEventArgs eventArgs)
    {
        if (_disposed || !IsOpen)
        {
            return;
        }

        IsOpen = false;
        IsPlaying = false;
        Source = null;
        PlaybackFailed?.Invoke(this, eventArgs);
    }

    private void OnMediaEnded(object? sender, EventArgs eventArgs)
    {
        if (_disposed || !IsOpen || !IsPlaying)
        {
            return;
        }

        Player.Position = TimeSpan.Zero;
        Player.Play();
    }

    private void CancelOpening()
    {
        var cancellation = _openingCancellation;
        var onOpened = _openingMediaOpened;
        var onFailed = _openingMediaFailed;
        _openingCancellation = null;
        _openingMediaOpened = null;
        _openingMediaFailed = null;

        if (onOpened is not null)
        {
            Player.MediaOpened -= onOpened;
        }

        if (onFailed is not null)
        {
            Player.MediaFailed -= onFailed;
        }

        cancellation?.Cancel();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        IsOpen = false;
        IsPlaying = false;
        Source = null;
        Player.MediaEnded -= OnMediaEnded;
        CancelOpening();
        Player.MediaFailed -= OnPlaybackMediaFailed;
        PlaybackFailed = null;
        _lifetimeCancellation.Cancel();
        Player.Stop();
        Player.Close();
    }
}
