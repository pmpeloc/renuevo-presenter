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

        // Drained to Stream.Null: stdout content is never consumed, only read to keep the
        // pipe from filling up and stalling the process.
        var stdoutDrainTask = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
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
        finally
        {
            // Always await the drain tasks before the enclosing `using var process` disposes
            // the process and tears down its standard streams out from under them. Exceptions
            // here (e.g. ObjectDisposedException on a stream read that lost the race) are
            // swallowed: the tail buffer is discarded anyway on a failed/cancelled/timed-out
            // run, and they must not mask the real exception being propagated from this block.
            await AwaitDrainTasksIgnoringExceptionsAsync(stdoutDrainTask, stderrDrainTask);
        }

        return new ProcessResult(process.ExitCode, string.Join(Environment.NewLine, standardErrorTail));
    }

    private static async Task AwaitDrainTasksIgnoringExceptionsAsync(params Task[] drainTasks)
    {
        try
        {
            await Task.WhenAll(drainTasks);
        }
        catch
        {
            // Best-effort drain; see caller for rationale.
        }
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
