using System.Globalization;
using System.Text.RegularExpressions;
using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Media;

/// <summary>
/// Normaliza medios según lo decidido: video x265 CRF 22 máx 1080p30 AAC 128k
/// (H.264 mientras no esté confirmado el soporte HEVC), imagen WebP q82 lado
/// mayor 1920. Argumentos siempre separados, nunca shell.
/// </summary>
public sealed partial class MediaConverter(string toolsDir, string mediaDir, Func<bool> hevcSupported)
{
    public event Action<string, double>? Progress;

    private string FfmpegPath => Path.Combine(toolsDir, "ffmpeg.exe");
    private string FfprobePath => Path.Combine(toolsDir, "ffprobe.exe");

    public async Task<string> ConvertAsync(MediaRecord media, string sourcePath)
    {
        Directory.CreateDirectory(mediaDir);
        return media.Kind == "image"
            ? await ConvertImageAsync(media, sourcePath)
            : await ConvertVideoAsync(media, sourcePath);
    }

    private async Task<string> ConvertImageAsync(MediaRecord media, string sourcePath)
    {
        var file = $"{media.Hash}.webp";
        var (code, stderr) = await Ffmpeg.RunAsync(FfmpegPath,
        [
            "-y", "-i", sourcePath,
            "-vf", @"scale=w=min(1920\,iw):h=min(1920\,ih):force_original_aspect_ratio=decrease",
            "-quality", "82",
            Path.Combine(mediaDir, file),
        ]);
        if (code != 0)
        {
            throw new InvalidOperationException(LastLines(stderr));
        }
        return file;
    }

    private async Task<string> ConvertVideoAsync(MediaRecord media, string sourcePath)
    {
        var durationText = await Ffmpeg.RunFfprobeAsync(FfprobePath,
            ["-v", "error", "-show_entries", "format=duration", "-of", "default=nw=1:nk=1", sourcePath]);
        double.TryParse(durationText, NumberStyles.Float, CultureInfo.InvariantCulture, out var duration);

        var file = $"{media.Hash}.mp4";
        string[] codec = hevcSupported()
            ? ["-c:v", "libx265", "-tag:v", "hvc1"]
            : ["-c:v", "libx264"];
        var (code, stderr) = await Ffmpeg.RunAsync(FfmpegPath,
        [
            "-y", "-i", sourcePath,
            "-vf", @"scale=w=min(1920\,iw):h=min(1080\,ih):force_original_aspect_ratio=decrease:force_divisible_by=2",
            "-r", "30",
            .. codec,
            "-crf", "22", "-preset", "medium",
            "-c:a", "aac", "-b:a", "128k",
            "-movflags", "+faststart",
            Path.Combine(mediaDir, file),
        ], line =>
        {
            if (duration > 0 && TimePattern().Match(line) is { Success: true } match)
            {
                var elapsed = TimeSpan.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture).TotalSeconds;
                Progress?.Invoke(media.Id, Math.Clamp(elapsed / duration, 0, 1));
            }
        });
        if (code != 0)
        {
            throw new InvalidOperationException(LastLines(stderr));
        }

        // Miniatura para la grilla; si falla no bloquea la conversión.
        await Ffmpeg.RunAsync(FfmpegPath,
        [
            "-y", "-ss", "0.5", "-i", Path.Combine(mediaDir, file),
            "-frames:v", "1", "-vf", "scale=320:-2",
            Path.Combine(mediaDir, $"{media.Hash}.jpg"),
        ]);
        return file;
    }

    private static string LastLines(string stderr)
    {
        var lines = stderr.TrimEnd().Split('\n');
        return string.Join(" | ", lines[^Math.Min(3, lines.Length)..]).Trim();
    }

    [GeneratedRegex(@"time=(\d+:\d+:\d+\.\d+)")]
    private static partial Regex TimePattern();
}
