using System.Text.Json;

namespace Renuevo.Presenter.Ffmpeg;

public sealed record MediaProbeResult(bool HasVideo, bool HasAudio, double DurationSeconds);

public static class MediaProbe
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(15);

    public static MediaProbeResult ParseJson(string ffprobeJson)
    {
        using var document = JsonDocument.Parse(ffprobeJson);
        var root = document.RootElement;

        var hasVideo = false;
        var hasAudio = false;
        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var stream in streams.EnumerateArray())
            {
                if (!stream.TryGetProperty("codec_type", out var codecType))
                {
                    continue;
                }

                switch (codecType.GetString())
                {
                    case "video":
                        hasVideo = true;
                        break;
                    case "audio":
                        hasAudio = true;
                        break;
                }
            }
        }

        if (!hasVideo)
        {
            throw new FormatException("La salida de FFprobe no contiene un stream de video.");
        }

        var durationSeconds = 0.0;
        if (root.TryGetProperty("format", out var format) &&
            format.TryGetProperty("duration", out var durationProperty) &&
            double.TryParse(
                durationProperty.GetString(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedDuration))
        {
            durationSeconds = parsedDuration;
        }

        return new MediaProbeResult(hasVideo, hasAudio, durationSeconds);
    }

    public static async Task<MediaProbeResult> InspectAsync(
        string ffprobeExecutablePath,
        string mediaFilePath,
        CancellationToken cancellationToken = default)
    {
        string[] arguments =
        [
            "-v", "error",
            "-print_format", "json",
            "-show_format",
            "-show_streams",
            mediaFilePath,
        ];

        var result = await ProcessRunner.RunAsync(ffprobeExecutablePath, arguments, ProbeTimeout, cancellationToken);
        return ParseJson(result.StandardOutput);
    }
}
