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

    /// <summary>
    /// Un video ya convertido (bajado de la nube o re-encolado al arrancar) puede venir
    /// en HEVC desde otra compu. Si esta máquina no lo decodifica, se recodifica a H.264
    /// en el mismo archivo; si no, queda intacto.
    /// </summary>
    public async Task<string> EnsurePlayableAsync(MediaRecord media)
    {
        var file = media.File ?? throw new FileNotFoundException("medio sin archivo convertido");
        var path = Path.Combine(mediaDir, file);
        if (media.Kind != "video" || hevcSupported())
        {
            return file;
        }
        var codec = await Ffmpeg.RunFfprobeAsync(FfprobePath,
            ["-v", "error", "-select_streams", "v:0", "-show_entries", "stream=codec_name", "-of", "default=nw=1:nk=1", path]);
        if (codec != "hevc")
        {
            return file;
        }
        var original = Path.Combine(mediaDir, $"{media.Hash}.orig.mp4");
        File.Move(path, original, overwrite: true);
        try
        {
            var converted = await ConvertVideoAsync(media, original);
            File.Delete(original);
            return converted;
        }
        catch
        {
            // no perder el archivo: vuelve a su lugar aunque no se pueda reproducir acá
            File.Move(original, path, overwrite: true);
            throw;
        }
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
        var (code, stderr) = await Ffmpeg.RunAsync(FfmpegPath,
        [
            // también al leer: sin esto FFmpeg usa todos los núcleos aunque la escritura esté limitada
            "-y", "-threads", Math.Max(1, Environment.ProcessorCount / 2).ToString(CultureInfo.InvariantCulture), "-i", sourcePath,
            "-vf", @"scale=w=min(1920\,iw):h=min(1080\,ih):force_original_aspect_ratio=decrease:force_divisible_by=2",
            "-r", "30",
            .. VideoEncoderArgs(hevcSupported(), Environment.ProcessorCount),
            "-crf", "22",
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
        try
        {
            await EnsurePreviewAsync(media.Hash);
        }
        catch (Exception)
        {
            // sin copia chica el operador ve la miniatura fija, como siempre
        }
        return file;
    }

    /// <summary>
    /// Códec del video grande. Pedido del dueño (2026-12-17): tiene que andar en una netbook de
    /// 2 núcleos, así que FFmpeg deja libre la mitad de los núcleos (mínimo usa 1) para la
    /// proyección y usa un preset rápido (termina antes; el archivo pesa un poco más, misma CRF).
    /// </summary>
    public static string[] VideoEncoderArgs(bool hevc, int processorCount)
    {
        var threads = Math.Max(1, processorCount / 2).ToString(CultureInfo.InvariantCulture);
        // libx265 no toma -threads: su equivalente es el tamaño del pool
        return hevc
            ? ["-c:v", "libx265", "-tag:v", "hvc1", "-preset", "veryfast", "-x265-params", $"pools={threads}"]
            : ["-c:v", "libx264", "-preset", "veryfast", "-threads", threads];
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _makingPreview = new();
    // de a una: la primera vez que se tocan varios videos seguidos no se junta un FFmpeg por cada uno
    private readonly SemaphoreSlim _previewTurn = new(1);

    /// <summary>
    /// Un solo núcleo también para leer el video (<c>-threads</c> antes de <c>-i</c>): sin eso FFmpeg los
    /// usa todos, y esto corre justo cuando el operador acaba de cambiar de fondo.
    /// </summary>
    public static string[] PreviewArgs(string source, string target) =>
    [
        "-y", "-threads", "1", "-i", source,
        "-an",
        "-filter_threads", "1", "-vf", "scale=-2:180",
        "-r", "15", "-g", "15", // un cuadro clave por segundo: saltar a cualquier punto es inmediato
        "-c:v", "libx264", "-preset", "veryfast", "-crf", "32", "-pix_fmt", "yuv420p", "-threads", "1",
        "-movflags", "+faststart",
        target,
    ];

    /// <summary>
    /// Copia chica del video (180p, 15 fps, sin audio, siempre H.264) para que el operador
    /// vea el fondo en movimiento en su vista previa sin decodificar el video grande otra
    /// vez. Devuelve true solo si la acaba de crear.
    /// </summary>
    public async Task<bool> EnsurePreviewAsync(string hash)
    {
        var source = Path.Combine(mediaDir, $"{hash}.mp4");
        var preview = Path.Combine(mediaDir, $"{hash}.preview.mp4");
        if (File.Exists(preview) || !File.Exists(source) || !_makingPreview.TryAdd(hash, 0))
        {
            return false;
        }
        // a un archivo temporal: la vista previa nunca levanta una copia a medio escribir
        var temp = Path.Combine(mediaDir, $"{hash}.preview.tmp.mp4");
        var waited = false;
        try
        {
            await _previewTurn.WaitAsync();
            waited = true;
            var (code, _) = await Ffmpeg.RunAsync(FfmpegPath,
                PreviewArgs(source, temp));
            if (code != 0)
            {
                return false;
            }
            File.Move(temp, preview, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(temp); // no falla si no existe
            _makingPreview.TryRemove(hash, out _);
            if (waited)
            {
                _previewTurn.Release();
            }
        }
    }

    private static string LastLines(string stderr)
    {
        var lines = stderr.TrimEnd().Split('\n');
        return string.Join(" | ", lines[^Math.Min(3, lines.Length)..]).Trim();
    }

    [GeneratedRegex(@"time=(\d+:\d+:\d+\.\d+)")]
    private static partial Regex TimePattern();
}
