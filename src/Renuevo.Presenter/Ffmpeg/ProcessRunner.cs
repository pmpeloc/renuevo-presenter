using System.Diagnostics;
using System.IO;

namespace Renuevo.Presenter.Ffmpeg;

public sealed record ProcessResult(int ExitCode, string StandardErrorTail);

public static class ProcessRunner
{
    private const int StandardErrorTailLines = 50;

    public static async Task<ProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        using var process = CreateProcess(executablePath, arguments);
        var standardErrorTail = new Queue<string>(StandardErrorTailLines);

        process.Start();

        var stdoutDrainTask = process.StandardOutput.ReadToEndAsync();
        var stderrDrainTask = DrainStandardErrorTailAsync(process.StandardError, standardErrorTail);

        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
        using var killOnCancel = linkedCts.Token.Register(static state => TryKill((Process)state!), process);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Process '{executablePath}' did not exit within {timeout}.");
        }

        await Task.WhenAll(stdoutDrainTask, stderrDrainTask);

        return new ProcessResult(process.ExitCode, string.Join(Environment.NewLine, standardErrorTail));
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The process already exited between the check and the kill attempt.
        }
    }

    private static Process CreateProcess(string executablePath, IReadOnlyList<string> arguments)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(executablePath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        return process;
    }

    private static async Task DrainStandardErrorTailAsync(StreamReader reader, Queue<string> tail)
    {
        string? line;
        while ((line = await reader.ReadLineAsync()) is not null)
        {
            if (tail.Count == StandardErrorTailLines)
            {
                tail.Dequeue();
            }

            tail.Enqueue(line);
        }
    }
}
