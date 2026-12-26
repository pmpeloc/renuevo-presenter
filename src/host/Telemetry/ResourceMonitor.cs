using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RenuevoPresenter.Host.Telemetry;

/// <summary>
/// Monitor de recursos en segundo plano (pedido del dueño, 2026-12-26): mide cada 5 segundos cuánto usan
/// la app y la compu, y anota cada vez que algo se traba con lo que estaba pasando. No tiene ventana;
/// se puede mirar en Ajustes. No guarda letras ni datos de personas.
/// </summary>
public sealed class ResourceMonitor : IDisposable
{
    public const int StallMs = 400;
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);
    private static readonly string[] PageKinds = ["operador", "salida", "fondo"];

    private readonly TelemetryStore _store;
    private readonly TelemetryLog _log;
    private readonly Func<string> _describe;
    private readonly Dictionary<int, TimeSpan> _cpuBefore = [];
    private readonly Lock _tickLock = new();
    private System.Threading.Timer? _timer;
    private SynchronizationContext? _ui;
    private Func<IEnumerable<int>>? _webProcesses;
    private volatile int[] _webIds = [];
    private long _uiAskedAt; // 0 = la ventana ya contestó
    private long _lastTick;
    private (long Idle, long Total) _systemBefore;
    private DateTimeOffset _lastSave = DateTimeOffset.Now;

    public UsageSample? Now { get; private set; }

    /// <summary>Cómo viene la sincronización, para guardarlo con lo medido.</summary>
    public Func<string>? DescribeSync { get; init; }

    /// <param name="describe">Qué hay al aire en este momento, para acompañar cada freno.</param>
    public ResourceMonitor(TelemetryStore store, string version, Func<string> describe)
    {
        _store = store;
        _describe = describe;
        _log = new TelemetryLog(version, Environment.ProcessorCount, Memory().TotalMb, DateTimeOffset.Now);
    }

    public void Start()
    {
        _timer = new System.Threading.Timer(_ => Safely(Tick), null, Every, Timeout.InfiniteTimeSpan);
        if (_store.Pending)
        {
            // lo que no se pudo subir la vez pasada; con el arranque ya terminado, para no sumarle trabajo
            _ = Task.Delay(TimeSpan.FromMinutes(1)).ContinueWith(_ => _store.UploadAsync(TimeSpan.FromSeconds(20)), TaskScheduler.Default);
        }
    }

    /// <summary>Desde acá también se mide si la ventana deja de responder, y cuánto usan sus páginas.</summary>
    public void WatchWindow(SynchronizationContext ui, Func<IEnumerable<int>> webProcesses)
    {
        _webProcesses = webProcesses;
        _ui = ui;
    }

    public void Tick()
    {
        lock (_tickLock)
        {
            AskWindow();
            var now = Stopwatch.GetTimestamp();
            var seconds = _lastTick == 0 ? 0 : Stopwatch.GetElapsedTime(_lastTick, now).TotalSeconds;
            _lastTick = now;

            var alive = new HashSet<int>();
            var ffmpeg = Media.Ffmpeg.RunningIds();
            var app = Usage([Environment.ProcessId], seconds, alive);
            var web = Usage(_webIds, seconds, alive);
            var converting = Usage(ffmpeg, seconds, alive);
            var powerPoint = Usage(Ids("POWERPNT"), seconds, alive);
            foreach (var gone in _cpuBefore.Keys.Where(id => !alive.Contains(id)).ToList())
            {
                _cpuBefore.Remove(gone);
            }

            Now = new UsageSample(SystemCpu(), app.Cpu, web.Cpu, converting.Cpu, powerPoint.Cpu,
                Memory().FreeMb, app.Mb, web.Mb, ffmpeg.Length);
            _log.Add(Now, DateTimeOffset.Now);
        }
        if (DateTimeOffset.Now - _lastSave > TimeSpan.FromMinutes(1))
        {
            _lastSave = DateTimeOffset.Now;
            _store.Save(Snapshot());
        }
    }

    public void Stall(string kind, double ms, string? detail = null)
    {
        var usage = Now;
        var parts = new[]
        {
            detail,
            _describe(),
            usage is null ? null : $"CPU {usage.Cpu:0}%, libre {usage.FreeMb} MB, FFmpeg {usage.FfmpegCount}",
        };
        _log.AddStall(kind, (int)ms, string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p))), DateTimeOffset.Now);
    }

    /// <summary>Lo que miden las páginas. Devuelve false si no tiene sentido (borde de confianza).</summary>
    public bool FromPage(string? kind, double? ms, int? dropped, int? frames)
    {
        if (kind == "cuadros" && dropped is >= 0 and < 100_000 && frames is >= 0 and < 100_000)
        {
            _log.AddFrames(dropped.Value, frames.Value, DateTimeOffset.Now);
            return true;
        }
        if (!PageKinds.Contains(kind) || ms is not (> 0 and < 120_000))
        {
            return false;
        }
        Stall(kind!, ms.Value);
        return true;
    }

    public TelemetrySession Snapshot(bool closed = false) =>
        _log.Snapshot(DateTimeOffset.Now, closed) with { Sync = DescribeSync?.Invoke() };

    /// <summary>Al cerrar la app: guarda y sube, sin demorar el cierre más que <paramref name="limit"/>.</summary>
    public void Finish(TimeSpan limit)
    {
        Dispose();
        Safely(() =>
        {
            _store.Save(Snapshot(closed: true));
            Task.Run(() => _store.UploadAsync(limit)).GetAwaiter().GetResult();
        });
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }

    // el monitor nunca puede voltear la app: si algo no se puede medir o guardar, se sigue
    private void Safely(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
        try
        {
            _timer?.Change(Every, Timeout.InfiniteTimeSpan); // recién al terminar: nunca dos juntas
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // Se le deja un mensaje a la ventana y se mide cuánto tarda en atenderlo: eso es lo que el
    // operador siente como "se tildó". Si todavía no contestó el anterior, no se le suma otro.
    private void AskWindow()
    {
        if (_ui is null || Interlocked.CompareExchange(ref _uiAskedAt, Stopwatch.GetTimestamp(), 0) != 0)
        {
            return;
        }
        _ui.Post(_ =>
        {
            var waited = Stopwatch.GetElapsedTime(Interlocked.Exchange(ref _uiAskedAt, 0)).TotalMilliseconds;
            try
            {
                _webIds = _webProcesses?.Invoke().ToArray() ?? [];
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                _webIds = []; // la ventana se está cerrando
            }
            if (waited >= StallMs)
            {
                Stall("ventana", waited);
            }
        }, null);
    }

    private (double Cpu, int Mb) Usage(IEnumerable<int> ids, double seconds, HashSet<int> alive)
    {
        double used = 0;
        long bytes = 0;
        foreach (var id in ids)
        {
            try
            {
                using var process = Process.GetProcessById(id);
                var total = process.TotalProcessorTime;
                bytes += process.WorkingSet64;
                if (_cpuBefore.TryGetValue(id, out var before) && total > before)
                {
                    used += (total - before).TotalSeconds;
                }
                _cpuBefore[id] = total;
                alive.Add(id);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // terminó justo ahora, o no se deja medir
            }
        }
        var percent = seconds <= 0 ? 0 : Math.Min(100, 100 * used / seconds / Environment.ProcessorCount);
        return (Math.Round(percent, 1), (int)(bytes >> 20));
    }

    private static int[] Ids(string name)
    {
        var found = Process.GetProcessesByName(name);
        var ids = found.Select(p => p.Id).ToArray();
        foreach (var process in found)
        {
            process.Dispose();
        }
        return ids;
    }

    private double SystemCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }
        var total = kernel + user; // kernel ya incluye el tiempo ocioso
        var (idleBefore, totalBefore) = _systemBefore;
        _systemBefore = (idle, total);
        return totalBefore == 0 || total <= totalBefore
            ? 0
            : Math.Round(Math.Clamp(100.0 * (1 - (double)(idle - idleBefore) / (total - totalBefore)), 0, 100), 1);
    }

    private static (int FreeMb, int TotalMb) Memory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? ((int)(status.AvailPhys >> 20), (int)(status.TotalPhys >> 20)) : (0, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
