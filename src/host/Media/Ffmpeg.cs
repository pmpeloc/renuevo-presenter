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
        try
        {
            // prioridad baja: la conversión usa los ciclos sobrantes, nunca compite con la proyección
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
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
        await process.WaitForExitAsync(cancellation);
        return (process.ExitCode, stderr.ToString());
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
