using System.Diagnostics;
using System.Windows.Media;
using WpfRectangle = System.Windows.Shapes.Rectangle;

namespace Renuevo.Presenter.Media;

public sealed class BackgroundPlayer : IDisposable
{
    private static readonly TimeSpan SmoothDuration = TimeSpan.FromMilliseconds(400);
    private readonly WpfRectangle _layerA;
    private readonly WpfRectangle _layerB;
    private readonly BackgroundSlot _slotA = new();
    private readonly BackgroundSlot _slotB = new();
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly CancellationTokenSource _disposeCancellation = new();
    private BackgroundSlot _active;
    private BackgroundSlot _inactive;
    private double _activeVolumeFactor = 1;
    private double _inactiveVolumeFactor;
    private double _volume = 1;
    private bool _isMuted = true;
    private bool _isPaused;
    private bool _resumeAfterPause;
    private bool _disposed;

    public BackgroundPlayer(WpfRectangle layerA, WpfRectangle layerB)
    {
        _layerA = layerA ?? throw new ArgumentNullException(nameof(layerA));
        _layerB = layerB ?? throw new ArgumentNullException(nameof(layerB));
        _active = _slotA;
        _inactive = _slotB;
        _slotA.PlaybackFailed += OnSlotPlaybackFailed;
        _slotB.PlaybackFailed += OnSlotPlaybackFailed;
        _layerA.Fill = _slotA.Brush;
        _layerB.Fill = _slotB.Brush;
        _layerA.Opacity = 0;
        _layerB.Opacity = 0;
        ApplyVolumes();
    }

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            ApplyVolumes();
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            _isMuted = value;
            ApplyVolumes();
        }
    }

    public bool IsPlaying => _active.IsPlaying || _inactive.IsPlaying;
    public bool HasOpenMedia => !_disposed && _active.IsOpen;

    // Same brush instances assigned to _layerA/_layerB.Fill for the lifetime of this player (see
    // the constructor): WPF allows the same MediaPlayer's VideoDrawing/DrawingBrush to be
    // referenced from additional Rectangle elements in other visual trees without duplicating the
    // decoder, so a future live-mirror consumer can reuse these directly.
    public System.Windows.Media.Brush LayerABrush => _slotA.Brush;
    public System.Windows.Media.Brush LayerBBrush => _slotB.Brush;

    public event EventHandler<ExceptionEventArgs>? PlaybackFailed;

    // Raised from the single point (SetOpacity) that mutates _layerA/_layerB.Opacity, so every
    // existing call site (PlayCoreAsync, TransitionCompatibleAsync, TransitionSmoothAsync,
    // SwapSlots, OnSlotPlaybackFailed) reports opacity changes automatically without duplicating
    // the raise at each site.
    public event EventHandler<double>? LayerAOpacityChanged;
    public event EventHandler<double>? LayerBOpacityChanged;

    public Task PlayAsync(Uri source, CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(token => PlayCoreAsync(source, token), cancellationToken);

    // Opens and immediately closes a throwaway MediaPlayer, independent of the active/inactive
    // slots. The first Open() a process ever makes pays a one-time Media Foundation pipeline
    // initialization cost (measured: ~250-500ms beyond a "warm" open) that every later Open() -
    // of any file, not just this one - no longer pays. Calling this once when the output window
    // opens moves that cost off the operator's first real "Reproducir" click. Best-effort: even
    // a failed open (missing file) still exercises enough of the pipeline to help, and a warm-up
    // must never surface an error, so failures are swallowed rather than thrown.
    public static async Task WarmUpAsync(Uri source)
    {
        var player = new MediaPlayer();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler onOpened = (_, _) => completion.TrySetResult();
        EventHandler<ExceptionEventArgs> onFailed = (_, _) => completion.TrySetResult();
        player.MediaOpened += onOpened;
        player.MediaFailed += onFailed;

        try
        {
            player.Open(source);
            await completion.Task;
        }
        catch
        {
            // Best-effort only: a warm-up attempt must never surface an error to its caller.
        }
        finally
        {
            player.MediaOpened -= onOpened;
            player.MediaFailed -= onFailed;
            player.Close();
        }
    }

    public Task TransitionToAsync(
        Uri source,
        BackgroundTransitionMode mode,
        TimeSpan duration,
        CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(
            token => mode switch
            {
                BackgroundTransitionMode.Compatible => TransitionCompatibleAsync(source, duration, token),
                BackgroundTransitionMode.Smooth => TransitionSmoothAsync(source, token),
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
            },
            cancellationToken);

    public void Pause()
    {
        if (_disposed || _isPaused)
        {
            return;
        }

        _resumeAfterPause = IsPlaying;
        _isPaused = true;
        _active.Pause();
        _inactive.Pause();
        ApplyVolumes();
    }

    public void Resume()
    {
        if (_disposed || !_isPaused)
        {
            return;
        }

        _isPaused = false;
        if (_resumeAfterPause)
        {
            _active.Play();
            _inactive.Play();
        }

        _resumeAfterPause = false;
        ApplyVolumes();
    }

    private async Task PlayCoreAsync(Uri source, CancellationToken cancellationToken)
    {
        _inactive.Close();
        SetOpacity(_inactive, 0);
        _inactiveVolumeFactor = 0;
        _active.Close();
        SetOpacity(_active, 1);
        _activeVolumeFactor = 1;

        try
        {
            await _active.OpenAsync(source, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ApplyVolumes();
            if (_isPaused)
            {
                _resumeAfterPause = true;
            }
            else
            {
                _active.Play();
            }
        }
        catch
        {
            _active.Close();
            SetOpacity(_active, 0);
            _activeVolumeFactor = 0;
            ApplyVolumes();
            throw;
        }
    }

    private async Task TransitionCompatibleAsync(
        Uri source,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        if (!_active.IsOpen)
        {
            await PlayCoreAsync(source, cancellationToken);
            return;
        }

        _inactive.Close();
        SetOpacity(_inactive, 0);
        _inactiveVolumeFactor = 0;
        var previousSource = _active.Source!;
        var previousPosition = TimeSpan.Zero;
        var shouldContinue = _active.IsPlaying || (_isPaused && _resumeAfterPause);
        var activeWasClosed = false;

        try
        {
            await AnimateAsync(
                duration / 2,
                progress =>
                {
                    SetOpacity(_active, 1 - progress);
                    _activeVolumeFactor = 1 - progress;
                    ApplyVolumes();
                },
                cancellationToken);

            activeWasClosed = true;
            previousPosition = _active.Position;
            _active.Close();
            SetOpacity(_active, 0);
            _activeVolumeFactor = 0;
            await _inactive.OpenAsync(source, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ApplyVolumes();
            if (_isPaused)
            {
                _resumeAfterPause = true;
            }
            else
            {
                _inactive.Play();
            }

            await AnimateAsync(
                duration / 2,
                progress =>
                {
                    SetOpacity(_inactive, progress);
                    _inactiveVolumeFactor = progress;
                    ApplyVolumes();
                },
                cancellationToken);

            SwapSlots();
        }
        catch
        {
            _inactive.Close();
            SetOpacity(_inactive, 0);
            _inactiveVolumeFactor = 0;
            if (!activeWasClosed && _active.IsOpen)
            {
                SetOpacity(_active, 1);
                _activeVolumeFactor = 1;
            }
            else if (activeWasClosed && !_disposed)
            {
                try
                {
                    await _active.OpenAsync(previousSource, _disposeCancellation.Token);
                    _disposeCancellation.Token.ThrowIfCancellationRequested();
                    _active.Position = previousPosition;
                    SetOpacity(_active, 1);
                    _activeVolumeFactor = 1;
                    _resumeAfterPause = _isPaused && shouldContinue;
                    ApplyVolumes();
                    if (!_isPaused && shouldContinue)
                    {
                        _active.Play();
                    }
                }
                catch
                {
                    _active.Close();
                    SetOpacity(_active, 0);
                    _activeVolumeFactor = 0;
                    _resumeAfterPause = false;
                }
            }

            ApplyVolumes();
            throw;
        }
    }

    private async Task TransitionSmoothAsync(Uri source, CancellationToken cancellationToken)
    {
        if (!_active.IsOpen)
        {
            await PlayCoreAsync(source, cancellationToken);
            return;
        }

        _inactive.Close();
        SetOpacity(_inactive, 0);
        _inactiveVolumeFactor = 0;

        try
        {
            await _inactive.OpenAsync(source, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ApplyVolumes();
            if (_isPaused)
            {
                _resumeAfterPause = true;
            }
            else
            {
                _inactive.Play();
            }

            await AnimateAsync(
                SmoothDuration,
                progress =>
                {
                    var frame = TransitionFrame.Smooth(progress);
                    SetOpacity(_active, frame.CurrentOpacity);
                    SetOpacity(_inactive, frame.NextOpacity);
                    _activeVolumeFactor = frame.CurrentVolumeFactor;
                    _inactiveVolumeFactor = frame.NextVolumeFactor;
                    ApplyVolumes();
                },
                cancellationToken);

            _active.Close();
            SwapSlots();
        }
        catch
        {
            _inactive.Close();
            SetOpacity(_inactive, 0);
            _inactiveVolumeFactor = 0;
            SetOpacity(_active, _active.IsOpen ? 1 : 0);
            _activeVolumeFactor = _active.IsOpen ? 1 : 0;
            ApplyVolumes();
            throw;
        }
    }

    private static async Task AnimateAsync(
        TimeSpan duration,
        Action<double> update,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (duration <= TimeSpan.Zero)
        {
            update(1);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        update(0);
        while (stopwatch.Elapsed < duration)
        {
            cancellationToken.ThrowIfCancellationRequested();
            update(stopwatch.Elapsed.TotalMilliseconds / duration.TotalMilliseconds);
            var remaining = duration - stopwatch.Elapsed;
            await Task.Delay(
                TimeSpan.FromMilliseconds(Math.Clamp(remaining.TotalMilliseconds, 1, 16)),
                cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        update(1);
    }

    private async Task RunExclusiveAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _disposeCancellation.Token);
        await _operationGate.WaitAsync(linkedCancellation.Token);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await action(linkedCancellation.Token);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private void SwapSlots()
    {
        (_active, _inactive) = (_inactive, _active);
        SetOpacity(_active, 1);
        SetOpacity(_inactive, 0);
        _activeVolumeFactor = 1;
        _inactiveVolumeFactor = 0;
        ApplyVolumes();
    }

    private void SetOpacity(BackgroundSlot slot, double opacity)
    {
        var clamped = Math.Clamp(opacity, 0, 1);
        if (ReferenceEquals(slot, _slotA))
        {
            _layerA.Opacity = clamped;
            LayerAOpacityChanged?.Invoke(this, clamped);
        }
        else
        {
            _layerB.Opacity = clamped;
            LayerBOpacityChanged?.Invoke(this, clamped);
        }
    }

    private void OnSlotPlaybackFailed(object? sender, ExceptionEventArgs eventArgs)
    {
        if (_disposed || sender is not BackgroundSlot slot)
        {
            return;
        }

        slot.Close();
        SetOpacity(slot, 0);
        if (ReferenceEquals(slot, _active))
        {
            _activeVolumeFactor = 0;
        }
        else
        {
            _inactiveVolumeFactor = 0;
        }

        ApplyVolumes();
        PlaybackFailed?.Invoke(this, eventArgs);
    }

    private void ApplyVolumes()
    {
        var effectiveVolume = _isMuted || _isPaused ? 0 : _volume;
        _active.SetVolume(effectiveVolume * _activeVolumeFactor);
        _inactive.SetVolume(effectiveVolume * _inactiveVolumeFactor);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _disposeCancellation.Cancel();
        _slotA.PlaybackFailed -= OnSlotPlaybackFailed;
        _slotB.PlaybackFailed -= OnSlotPlaybackFailed;
        _slotA.Dispose();
        _slotB.Dispose();
        PlaybackFailed = null;
        LayerAOpacityChanged = null;
        LayerBOpacityChanged = null;
    }
}
