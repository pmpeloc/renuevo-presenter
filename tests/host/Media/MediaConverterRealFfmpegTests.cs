using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Media;

namespace RenuevoPresenter.Host.Tests.Media;

/// <summary>Conversión real con el FFmpeg de tools/. Requiere tools/ffmpeg descargado.</summary>
public class MediaConverterRealFfmpegTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
    private string _tools = null!;

    public async Task InitializeAsync()
    {
        _tools = Ffmpeg.ToolsDir() ?? throw new InvalidOperationException(
            "tools/ffmpeg no encontrado: descargarlo antes de correr la suite");
        Directory.CreateDirectory(_root);

        var ffmpeg = Path.Combine(_tools, "ffmpeg.exe");
        await Ffmpeg.RunAsync(ffmpeg,
        [
            "-y",
            "-f", "lavfi", "-i", "testsrc=duration=2:size=640x480:rate=30",
            "-f", "lavfi", "-i", "sine=frequency=440:duration=2",
            "-c:v", "libx264", "-c:a", "aac", "-shortest",
            Path.Combine(_root, "in.mp4"),
        ]);
        await Ffmpeg.RunAsync(ffmpeg,
        [
            "-y", "-f", "lavfi", "-i", "color=c=red:size=2400x1200", "-frames:v", "1",
            Path.Combine(_root, "in.png"),
        ]);
    }

    public Task DisposeAsync()
    {
        Directory.Delete(_root, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Video_IsNormalizedToH264Aac_WithProgressReported()
    {
        var converter = new MediaConverter(_tools, _root, hevcSupported: () => false);
        var progress = new List<double>();
        converter.Progress += (_, value) => progress.Add(value);
        var media = new MediaRecord("id1", "vhash", "video", "in.mp4", null, "pending", null, "");

        var file = await converter.ConvertAsync(media, Path.Combine(_root, "in.mp4"));

        Assert.Equal("vhash.mp4", file);
        var codec = await Ffmpeg.RunFfprobeAsync(Path.Combine(_tools, "ffprobe.exe"),
            ["-v", "error", "-select_streams", "v:0", "-show_entries", "stream=codec_name", "-of", "default=nw=1:nk=1", Path.Combine(_root, file)]);
        Assert.Equal("h264", codec);
        var audio = await Ffmpeg.RunFfprobeAsync(Path.Combine(_tools, "ffprobe.exe"),
            ["-v", "error", "-select_streams", "a:0", "-show_entries", "stream=codec_name", "-of", "default=nw=1:nk=1", Path.Combine(_root, file)]);
        Assert.Equal("aac", audio);
        Assert.True(File.Exists(Path.Combine(_root, "vhash.jpg")), "falta la miniatura");
    }

    [Fact]
    public async Task Image_IsConvertedToWebp_CappedTo1920()
    {
        var converter = new MediaConverter(_tools, _root, hevcSupported: () => false);
        var media = new MediaRecord("id2", "ihash", "image", "in.png", null, "pending", null, "");

        var file = await converter.ConvertAsync(media, Path.Combine(_root, "in.png"));

        Assert.Equal("ihash.webp", file);
        var width = await Ffmpeg.RunFfprobeAsync(Path.Combine(_tools, "ffprobe.exe"),
            ["-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width", "-of", "default=nw=1:nk=1", Path.Combine(_root, file)]);
        Assert.Equal("1920", width);
    }
}
