using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

[assembly: InternalsVisibleTo("Renuevo.Presenter.Tests")]

namespace Renuevo.Presenter.Ffmpeg;

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardErrorTail);

public static class ProcessRunner
{
    private const int StandardErrorTailLines = 50;

    // Defensive cap only: ffprobe's JSON output is normally a few KB. This guards against a
    // pathological/misbehaving child process filling memory, it is not a normal operating limit.
    // Counts UTF-16 characters retained in the StringBuilder/string, not bytes: .NET strings use
    // ~2 bytes per char, so the worst-case retained managed memory is roughly twice this number
    // of bytes (~8 MB), not 4 MB.
    private const int StandardOutputMaxChars = 4 * 1024 * 1024;

    public static async Task<ProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        using var process = CreateProcess(executablePath, arguments);
        var standardErrorTail = new Queue<string>(StandardErrorTailLines);

        process.Start();

        var stdoutDrainTask = DrainStandardOutputAsync(process.StandardOutput, StandardOutputMaxChars);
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

        // Mirrors the drain tasks' best-effort swallowing above: on the success path a faulted
        // stdout drain (e.g. a stream read that lost a race) should not surface as an exception
        // here, it should simply yield whatever was captured (or nothing).
        var standardOutput = stdoutDrainTask.IsCompletedSuccessfully ? stdoutDrainTask.Result : string.Empty;

        return new ProcessResult(process.ExitCode, standardOutput, string.Join(Environment.NewLine, standardErrorTail));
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

    // Reads the whole stream, but only keeps the first `maxLength` characters; anything beyond
    // that is still read (and discarded) so the pipe never fills up and stalls the process, even
    // when the cap is hit. `internal` so the capping behavior can be exercised directly with a
    // small threshold, without spawning a process that emits megabytes of output.
    internal static async Task<string> DrainStandardOutputAsync(StreamReader reader, int maxLength)
    {
        var buffer = new char[8192];
        var builder = new StringBuilder(Math.Min(maxLength, buffer.Length));
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            if (builder.Length < maxLength)
            {
                var charsToKeep = Math.Min(read, maxLength - builder.Length);
                builder.Append(buffer, 0, charsToKeep);
            }
        }

        return builder.ToString();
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
