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

    [Theory]
    [InlineData(2, "1")]
    [InlineData(4, "2")]
    [InlineData(1, "1")]
    public void VideoEncoder_LeavesHalfTheCoresFree_AndUsesAFastPreset(int cores, string threads)
    {
        // Pedido del dueño (2026-12-17): en una netbook de 2 núcleos la conversión dejaba la app
        // trabada. FFmpeg usa la mitad de los núcleos (mínimo 1) y un preset rápido.
        var h264 = MediaConverter.VideoEncoderArgs(hevc: false, cores);
        Assert.Equal(["-c:v", "libx264", "-preset", "veryfast", "-threads", threads], h264);

        var hevc = MediaConverter.VideoEncoderArgs(hevc: true, cores);
        Assert.Equal(["-c:v", "libx265", "-tag:v", "hvc1", "-preset", "veryfast", "-x265-params", $"pools={threads}"], hevc);
    }

    [Fact]
    public async Task KillAll_StopsARunningFfmpeg_SoClosingTheAppDoesNotLeaveItRunning()
    {
        var ffmpeg = Path.Combine(_tools, "ffmpeg.exe");
        var run = Ffmpeg.RunAsync(ffmpeg,
            ["-y", "-re", "-f", "lavfi", "-i", "testsrc=duration=60:size=320x240:rate=30", Path.Combine(_root, "long.mp4")]);
        await Task.Delay(800);

        Ffmpeg.KillAll();

        var finished = await Task.WhenAny(run, Task.Delay(5000));
        Assert.Same(run, finished);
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
    public async Task Video_GetsASmallSilentH264Preview_ForTheOperator()
    {
        // aunque el video grande vaya en HEVC, la copia chica es H.264: se ve en cualquier compu
        var converter = new MediaConverter(_tools, _root, hevcSupported: () => true);
        var media = new MediaRecord("id5", "phash", "video", "in.mp4", null, "pending", null, "");

        await converter.ConvertAsync(media, Path.Combine(_root, "in.mp4"));

        Assert.Equal("hevc", await Codec("phash.mp4"));
        Assert.Equal("h264", await Codec("phash.preview.mp4"));
        Assert.Equal("180", await Probe("phash.preview.mp4", "v:0", "stream=height"));
        Assert.Equal("", await Probe("phash.preview.mp4", "a:0", "stream=codec_name")); // sin audio
        Assert.Empty(Directory.GetFiles(_root, "*.tmp.*"));
    }

    [Fact]
    public async Task EnsurePreview_MakesItOnce_ForVideosConvertedBeforeThisExisted()
    {
        var converter = new MediaConverter(_tools, _root, hevcSupported: () => false);

        Assert.True(await converter.EnsurePreviewAsync("in")); // in.mp4 ya estaba, sin copia chica
        Assert.True(File.Exists(Path.Combine(_root, "in.preview.mp4")));
        Assert.False(await converter.EnsurePreviewAsync("in")); // ya está: no se rehace
        Assert.False(await converter.EnsurePreviewAsync("no-existe"));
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

    [Fact]
    public async Task EnsurePlayable_HevcOnMachineWithoutSupport_IsRecodedToH264()
    {
        await Ffmpeg.RunAsync(Path.Combine(_tools, "ffmpeg.exe"),
        [
            "-y", "-i", Path.Combine(_root, "in.mp4"),
            "-c:v", "libx265", "-tag:v", "hvc1", "-c:a", "copy",
            Path.Combine(_root, "hevc.mp4"),
        ]);
        Assert.Equal("hevc", await Codec("hevc.mp4"));
        var converter = new MediaConverter(_tools, _root, hevcSupported: () => false);
        var media = new MediaRecord("id3", "hevc", "video", "in.mp4", "hevc.mp4", "pending", null, "");

        var file = await converter.EnsurePlayableAsync(media);

        Assert.Equal("hevc.mp4", file);
        Assert.Equal("h264", await Codec("hevc.mp4"));
        Assert.Empty(Directory.GetFiles(_root, "hevc.orig*"));
    }

    [Fact]
    public async Task EnsurePlayable_H264_IsLeftUntouched()
    {
        var converter = new MediaConverter(_tools, _root, hevcSupported: () => false);
        var media = new MediaRecord("id4", "in", "video", "in.mp4", "in.mp4", "pending", null, "");
        var before = File.GetLastWriteTimeUtc(Path.Combine(_root, "in.mp4"));

        Assert.Equal("in.mp4", await converter.EnsurePlayableAsync(media));
        Assert.Equal(before, File.GetLastWriteTimeUtc(Path.Combine(_root, "in.mp4")));
    }

    private Task<string> Codec(string file) => Probe(file, "v:0", "stream=codec_name");

    private Task<string> Probe(string file, string stream, string entry) => Ffmpeg.RunFfprobeAsync(Path.Combine(_tools, "ffprobe.exe"),
        ["-v", "error", "-select_streams", stream, "-show_entries", entry, "-of", "default=nw=1:nk=1", Path.Combine(_root, file)]);

    // Reporte del dueño (2026-12-26): al cambiar de fondo la app se tildaba unos 2 segundos. Cada
    // video tocado por primera vez lanzaba su FFmpeg, varios a la vez y con todos los núcleos.
    [Fact]
    public async Task EnsurePreview_OfSeveralVideos_MakesThemOneAtATime()
    {
        var converter = new MediaConverter(_tools, _root, hevcSupported: () => false);
        string[] names = ["p1", "p2", "p3"];
        foreach (var name in names)
        {
            await Ffmpeg.RunAsync(Path.Combine(_tools, "ffmpeg.exe"),
                ["-y", "-f", "lavfi", "-i", "testsrc=duration=8:size=1280x720:rate=30", "-c:v", "libx264", "-preset", "ultrafast", Path.Combine(_root, $"{name}.mp4")]);
        }

        var all = Task.WhenAll(names.Select(converter.EnsurePreviewAsync));
        var atOnce = 0;
        while (!all.IsCompleted)
        {
            atOnce = Math.Max(atOnce, Directory.GetFiles(_root, "*.preview.tmp.mp4").Length);
            await Task.Delay(5);
        }

        Assert.All(await all, Assert.True);
        Assert.Equal(1, atOnce);
    }

    [Fact]
    public void PreviewArgs_LimitReadingToo_NotJustWriting()
    {
        var args = MediaConverter.PreviewArgs("a.mp4", "b.mp4").ToList();
        var input = args.IndexOf("-i");

        // antes de -i vale para leer el video; después, solo para escribir la copia
        Assert.Equal("1", args[args.IndexOf("-threads") + 1]);
        Assert.True(args.IndexOf("-threads") < input);
        Assert.True(args.LastIndexOf("-threads") > input);
    }
}
