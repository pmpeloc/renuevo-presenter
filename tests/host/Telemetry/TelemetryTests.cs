using System.Net;
using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Server;
using RenuevoPresenter.Host.Telemetry;

namespace RenuevoPresenter.Host.Tests.Telemetry;

public sealed class TelemetryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 20, 30, 0, TimeSpan.FromHours(-3));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static UsageSample Sample(double cpu, int free = 4000) => new(cpu, 1, 2, 3, 0, free, 200, 500, 1);

    [Fact]
    public void Samples_AreSummarizedByMinute_WithAverageAndPeak()
    {
        var log = new TelemetryLog("0.1.54", 8, 16000, Start);
        log.Add(Sample(10), Start);
        log.Add(Sample(90, free: 1000), Start.AddSeconds(30));
        log.Add(Sample(20), Start.AddSeconds(61));

        var session = log.Snapshot(Start.AddSeconds(61), closed: false);
        Assert.Equal(2, session.Minutes.Count);
        Assert.Equal(50, session.Minutes[0].Cpu);
        Assert.Equal(90, session.Minutes[0].CpuMax);
        Assert.Equal(1000, session.Minutes[0].FreeMbMin);
        Assert.Equal(20, session.Minutes[1].Cpu);
    }

    [Fact]
    public void DroppedFrames_AreAddedToTheirMinute()
    {
        var log = new TelemetryLog("x", 8, 16000, Start);
        log.Add(Sample(10), Start);
        log.AddFrames(5, 900, Start.AddSeconds(10));
        log.AddFrames(2, 900, Start.AddSeconds(40));

        var minute = Assert.Single(log.Snapshot(Start, closed: false).Minutes);
        Assert.Equal((7, 1800), (minute.Dropped, minute.Frames));
    }

    [Fact]
    public void Stalls_AreLimited_KeepingTheSlowestInOrder()
    {
        var log = new TelemetryLog("x", 8, 16000, Start);
        for (var i = 0; i < TelemetryLog.MaxStalls + 50; i++)
        {
            log.AddStall("api", 400 + i, "goto", Start.AddSeconds(i));
        }

        var session = log.Snapshot(Start, closed: false);
        Assert.Equal(TelemetryLog.MaxStalls, session.Stalls.Count);
        Assert.Equal(450, session.Stalls[0].Ms); // los 50 más cortos quedaron afuera
        Assert.Equal(TelemetryLog.MaxStalls + 50, session.StallCount); // pero se sabe cuántos hubo
        Assert.Equal(session.Stalls.OrderBy(s => s.At), session.Stalls);
    }

    [Fact]
    public async Task Close_SavesAndUploads_TheLastSessionsTogether()
    {
        string? key = null, json = null;
        for (var i = 0; i < TelemetryStore.KeepSessions + 3; i++)
        {
            var store = new TelemetryStore(_dir, "Compu del Templo", (k, j) => { (key, json) = (k, j); return Task.CompletedTask; });
            var log = new TelemetryLog($"v{i}", 8, 16000, Start.AddHours(i));
            store.Save(log.Snapshot(Start.AddHours(i), closed: true));
            Assert.True(await store.UploadAsync(TimeSpan.FromSeconds(3)));
        }

        Assert.Equal("telemetry_compu-del-templo", key);
        var sessions = JsonDocument.Parse(json!).RootElement.GetProperty("sessions");
        Assert.Equal(TelemetryStore.KeepSessions, sessions.GetArrayLength());
        Assert.Equal($"v{TelemetryStore.KeepSessions + 2}", sessions[TelemetryStore.KeepSessions - 1].GetProperty("version").GetString());
        Assert.Equal(TelemetryStore.KeepSessions, Directory.GetFiles(_dir, "*.json").Length); // no crece para siempre
    }

    [Fact]
    public async Task Upload_WithoutInternetOrTooSlow_StaysPendingForTheNextTime()
    {
        var log = new TelemetryLog("x", 8, 16000, Start);
        var offline = new TelemetryStore(_dir, "pc", (_, _) => throw new HttpRequestException());
        Assert.False(offline.Pending);
        offline.Save(log.Snapshot(Start, closed: false));
        Assert.False(await offline.UploadAsync(TimeSpan.FromSeconds(3)));
        Assert.True(offline.Pending);

        var slow = new TelemetryStore(_dir, "pc", (_, _) => Task.Delay(Timeout.Infinite));
        Assert.False(await slow.UploadAsync(TimeSpan.FromMilliseconds(50)));

        var back = new TelemetryStore(_dir, "pc", (_, _) => Task.CompletedTask);
        Assert.True(back.Pending); // otra apertura de la app: lo de la vez pasada sigue esperando
        Assert.True(await back.UploadAsync(TimeSpan.FromSeconds(3)));
        Assert.False(back.Pending);
    }

    [Fact]
    public async Task Upload_SkipsAFileCutInHalf()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "20200101-000000.json"), "{\"version\":");
        string? json = null;
        var store = new TelemetryStore(_dir, "pc", (_, j) => { json = j; return Task.CompletedTask; });
        store.Save(new TelemetryLog("x", 8, 16000, Start).Snapshot(Start, closed: true));

        Assert.True(await store.UploadAsync(TimeSpan.FromSeconds(3)));
        Assert.Equal(1, JsonDocument.Parse(json!).RootElement.GetProperty("sessions").GetArrayLength());
    }

    [Fact]
    public async Task Api_ReceivesWhatThePagesMeasure_AndShowsItLive()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "index.html"), "<html></html>");
        using var monitor = new ResourceMonitor(new TelemetryStore(Path.Combine(_dir, "t"), "pc", null), "x", () => "fondo a.mp4");
        await using var server = await AppServer.StartAsync(_dir, port: 0, monitor: monitor);
        using var client = new HttpClient { BaseAddress = server.BaseUri };
        Task<HttpResponseMessage> Send(string body) =>
            client.PostAsync("/api/telemetry", new StringContent(body, Encoding.UTF8, "application/json"));

        (await Send("""{"kind":"salida","ms":2100}""")).EnsureSuccessStatusCode();
        (await Send("""{"kind":"cuadros","dropped":3,"frames":900}""")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Send("""{"kind":"cualquiera","ms":2100}""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send("""{"kind":"salida","ms":-5}""")).StatusCode);

        monitor.Tick();
        var live = JsonDocument.Parse(await client.GetStringAsync("/api/telemetry")).RootElement;
        Assert.True(live.GetProperty("now").GetProperty("appMb").GetInt32() > 0);
        var stall = Assert.Single(live.GetProperty("stalls").EnumerateArray());
        Assert.Equal(2100, stall.GetProperty("ms").GetInt32());
        Assert.Contains("fondo a.mp4", stall.GetProperty("context").GetString());
    }

    [Fact]
    public void Tick_MeasuresThisComputer_WithValuesThatMakeSense()
    {
        using var monitor = new ResourceMonitor(new TelemetryStore(_dir, "pc", null), "x", () => "") { DescribeSync = () => "bien, sin subir 2" };
        Assert.Equal("bien, sin subir 2", monitor.Snapshot().Sync);
        monitor.Tick();
        Thread.Sleep(200);
        monitor.Tick();

        var now = monitor.Now!;
        Assert.InRange(now.Cpu, 0, 100);
        Assert.InRange(now.App, 0, 100);
        Assert.InRange(now.FreeMb, 1, 4_000_000);
    }
}
