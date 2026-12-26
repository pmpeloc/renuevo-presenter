namespace RenuevoPresenter.Host.Telemetry;

/// <summary>Una medición. CPU en % del total de la compu; memoria en MB.</summary>
public sealed record UsageSample(
    double Cpu, double App, double Web, double Ffmpeg, double PowerPoint,
    int FreeMb, int AppMb, int WebMb, int FfmpegCount);

/// <summary>Resumen de un minuto: promedios, y el peor valor donde importa.</summary>
public sealed record UsageMinute(
    DateTimeOffset At, double Cpu, double CpuMax, double App, double Web, double Ffmpeg, double PowerPoint,
    int FreeMbMin, int AppMb, int WebMb, int FfmpegMax, int Dropped, int Frames);

/// <summary>Un momento en que algo se trabó, con lo que estaba pasando.</summary>
public sealed record Stall(DateTimeOffset At, string Kind, int Ms, string Context);

public sealed record TelemetrySession(
    string Version, int Cores, int TotalMb, DateTimeOffset Start, DateTimeOffset End, bool Closed,
    IReadOnlyList<UsageMinute> Minutes, int StallCount, IReadOnlyList<Stall> Stalls)
{
    /// <summary>Cómo venía la sincronización: sin esto, una compu que no sube nada no se entera nadie.</summary>
    public string? Sync { get; init; }
}

/// <summary>Lo medido desde que se abrió la app, resumido para que pese poco (4 horas ≈ 50 KB).</summary>
public sealed class TelemetryLog(string version, int cores, int totalMb, DateTimeOffset start)
{
    public const int MaxStalls = 200;
    private const int MaxMinutes = 720; // 12 horas: si queda abierta días, vale lo último

    private sealed class Bucket(DateTimeOffset at)
    {
        public readonly DateTimeOffset At = at;
        public readonly List<UsageSample> Samples = [];
        public int Dropped, Frames;
    }

    private readonly Lock _lock = new();
    private readonly List<UsageMinute> _minutes = [];
    private readonly List<Stall> _stalls = [];
    private Bucket? _open;
    private int _stallCount;

    public void Add(UsageSample sample, DateTimeOffset at)
    {
        lock (_lock)
        {
            At(at).Samples.Add(sample);
        }
    }

    public void AddFrames(int dropped, int frames, DateTimeOffset at)
    {
        lock (_lock)
        {
            var bucket = At(at);
            bucket.Dropped += dropped;
            bucket.Frames += frames;
        }
    }

    public void AddStall(string kind, int ms, string context, DateTimeOffset at)
    {
        lock (_lock)
        {
            _stallCount++;
            _stalls.Add(new Stall(at, kind, ms, context));
            if (_stalls.Count > MaxStalls)
            {
                _stalls.Remove(_stalls.MinBy(s => s.Ms)!);
            }
        }
    }

    public TelemetrySession Snapshot(DateTimeOffset now, bool closed)
    {
        lock (_lock)
        {
            IReadOnlyList<UsageMinute> minutes = _open is null ? [.. _minutes] : [.. _minutes, Summarize(_open)];
            return new TelemetrySession(version, cores, totalMb, start, now, closed, minutes, _stallCount, [.. _stalls]);
        }
    }

    private Bucket At(DateTimeOffset at)
    {
        var minute = at.AddTicks(-(at.Ticks % TimeSpan.TicksPerMinute));
        if (_open is null || minute > _open.At)
        {
            if (_open is not null)
            {
                _minutes.Add(Summarize(_open));
                if (_minutes.Count >= MaxMinutes)
                {
                    _minutes.RemoveAt(0);
                }
            }
            _open = new Bucket(minute);
        }
        return _open;
    }

    private static UsageMinute Summarize(Bucket bucket)
    {
        var s = bucket.Samples;
        double Average(Func<UsageSample, double> of) => s.Count == 0 ? 0 : Math.Round(s.Average(of), 1);
        int Max(Func<UsageSample, int> of) => s.Count == 0 ? 0 : s.Max(of);
        return new UsageMinute(bucket.At, Average(x => x.Cpu), s.Count == 0 ? 0 : s.Max(x => x.Cpu),
            Average(x => x.App), Average(x => x.Web), Average(x => x.Ffmpeg), Average(x => x.PowerPoint),
            s.Count == 0 ? 0 : s.Min(x => x.FreeMb), Max(x => x.AppMb), Max(x => x.WebMb), Max(x => x.FfmpegCount),
            bucket.Dropped, bucket.Frames);
    }
}
