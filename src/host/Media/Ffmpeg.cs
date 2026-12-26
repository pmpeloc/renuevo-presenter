using System.Diagnostics;
using System.Text;

namespace RenuevoPresenter.Host.Media;

public static class Ffmpeg
{
    /// <summary>Busca tools/ffmpeg subiendo desde el binario (repo) o junto al exe (instalado).</summary>
    public static string? ToolsDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tools", "ffmpeg");
            if (File.Exists(Path.Combine(candidate, "ffmpeg.exe")))
            {
                return candidate;
            }
        }
        return null;
    }

    public static async Task<(int ExitCode, string StdErr)> RunAsync(
        string exePath, IReadOnlyList<string> args, Action<string>? onStdErrLine = null,
        CancellationToken cancellation = default)
    {
        var info = new ProcessStartInfo(exePath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info)!;
        Running.TryAdd(process, 0);
        try
        {
            // la prioridad más baja: la conversión usa solo los ciclos sobrantes, nunca le quita
            // tiempo a la proyección (con BelowNormal una netbook se trababa igual)
            process.PriorityClass = ProcessPriorityClass.Idle;
        }
        catch (InvalidOperationException)
        {
            // el proceso pudo terminar instantáneamente; irrelevante
        }
        var stderr = new StringBuilder();
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                stderr.AppendLine(e.Data);
                onStdErrLine?.Invoke(e.Data);
            }
        };
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();
        try
        {
            await process.WaitForExitAsync(cancellation);
        }
        finally
        {
            Running.TryRemove(process, out _);
        }
        return (process.ExitCode, stderr.ToString());
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Process, byte> Running = new();

    /// <summary>Los FFmpeg de esta app que están trabajando ahora (para el monitor de recursos).</summary>
    public static int[] RunningIds()
    {
        var ids = new List<int>();
        foreach (var process in Running.Keys)
        {
            try
            {
                ids.Add(process.Id);
            }
            catch (InvalidOperationException)
            {
                // terminó justo ahora
            }
        }
        return [.. ids];
    }

    /// <summary>
    /// Al cerrar la app: un FFmpeg a mitad de conversión seguía corriendo solo (y la cola lo
    /// vuelve a empezar al abrir). Lo que quedó a medias se retoma al arrancar.
    /// </summary>
    public static void KillAll()
    {
        foreach (var process in Running.Keys)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
                // ya terminó
            }
        }
    }

    public static async Task<string> RunFfprobeAsync(string ffprobePath, IReadOnlyList<string> args)
    {
        var info = new ProcessStartInfo(ffprobePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }
        using var process = Process.Start(info)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output.Trim();
    }
}
