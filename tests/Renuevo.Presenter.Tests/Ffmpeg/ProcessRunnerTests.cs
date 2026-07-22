using System.Diagnostics;
using System.IO;
using System.Text;
using Renuevo.Presenter.Ffmpeg;
using Xunit;

namespace Renuevo.Presenter.Tests.Ffmpeg;

public sealed class ProcessRunnerTests
{
    private const string CmdExe = "cmd.exe";
    private static readonly TimeSpan TestGuardDuration = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task CapturesExitCodeAndStandardErrorTail()
    {
        var result = await ProcessRunner.RunAsync(
            CmdExe,
            ["/c", "echo fallo 1>&2 & exit /b 3"],
            TimeSpan.FromSeconds(10));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("fallo", result.StandardErrorTail);
    }

    [Fact]
    public async Task CapturesStandardOutput()
    {
        var result = await ProcessRunner.RunAsync(
            CmdExe,
            ["/c", "echo hello"],
            TimeSpan.FromSeconds(10));

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("hello", result.StandardOutput);
    }

    [Fact]
    public async Task DrainStandardOutputStopsAccumulatingPastTheLimit()
    {
        const int maxLength = 10;
        var source = new string('a', 1000);
        using var reader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(source)));

        var captured = await ProcessRunner.DrainStandardOutputAsync(reader, maxLength);

        Assert.Equal(maxLength, captured.Length);
        Assert.Equal(new string('a', maxLength), captured);
    }

    [Fact]
    public async Task CancelsProcessWhenTokenIsCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));

        var runTask = ProcessRunner.RunAsync(
            CmdExe,
            ["/c", "ping -n 31 127.0.0.1 >nul"],
            TimeSpan.FromSeconds(60),
            cts.Token);
        var timeoutGuardTask = Task.Delay(TestGuardDuration);

        var stopwatch = Stopwatch.StartNew();
        var winner = await Task.WhenAny(runTask, timeoutGuardTask);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TestGuardDuration,
            $"RunAsync did not return within the test guard window ({TestGuardDuration}); elapsed {stopwatch.Elapsed}.");
        Assert.Same(runTask, winner);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask);
    }

    [Fact]
    public async Task ThrowsWhenTimeoutElapsesEvenWithoutExternalCancellation()
    {
        var runTask = ProcessRunner.RunAsync(
            CmdExe,
            ["/c", "ping -n 11 127.0.0.1 >nul"],
            TimeSpan.FromMilliseconds(300));
        var timeoutGuardTask = Task.Delay(TestGuardDuration);

        var stopwatch = Stopwatch.StartNew();
        var winner = await Task.WhenAny(runTask, timeoutGuardTask);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TestGuardDuration,
            $"RunAsync did not return within the test guard window ({TestGuardDuration}); elapsed {stopwatch.Elapsed}.");
        Assert.Same(runTask, winner);

        await Assert.ThrowsAsync<TimeoutException>(() => runTask);
    }
}
