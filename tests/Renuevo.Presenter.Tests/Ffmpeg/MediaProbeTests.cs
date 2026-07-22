using Renuevo.Presenter.Ffmpeg;
using Xunit;

namespace Renuevo.Presenter.Tests.Ffmpeg;

public sealed class MediaProbeTests
{
    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    private static string ReadFixture(string name) => File.ReadAllText(FixturePath(name));

    [Fact]
    public void ParseJsonDetectsVideoAndAudioStreams()
    {
        var json = ReadFixture("sample-probe-valid.json");

        var result = MediaProbe.ParseJson(json);

        Assert.True(result.HasVideo);
        Assert.True(result.HasAudio);
        Assert.Equal(12.345, result.DurationSeconds, 3);
    }

    [Fact]
    public void ParseJsonDetectsMissingAudio()
    {
        var json = ReadFixture("sample-probe-no-audio.json");

        var result = MediaProbe.ParseJson(json);

        Assert.True(result.HasVideo);
        Assert.False(result.HasAudio);
        Assert.Equal(7.6, result.DurationSeconds, 3);
    }

    [Fact]
    public void ParseJsonThrowsWhenNoVideoStreamExists()
    {
        var json = ReadFixture("sample-probe-invalid.json");

        var exception = Assert.Throws<FormatException>(() => MediaProbe.ParseJson(json));

        Assert.Contains("no contiene un stream de video", exception.Message);
    }

    // InspectAsync sends ffprobe's real flags (-v error -print_format json -show_format
    // -show_streams <mediaFilePath>) ahead of the media path. None of those tokens is a switch
    // cmd.exe recognizes (only "/c"/"/k" are), so pointing ffprobeExecutablePath straight at
    // cmd.exe makes it start an interactive sub-shell instead of running anything (verified
    // empirically) rather than "type"ing a fixture. So this test stands up a tiny throwaway
    // .cmd stub - still a real external process launched through cmd.exe, not a Process mock -
    // that plays ffprobe's role by ignoring whatever fake flags it is called with and always
    // typing the fixture, to genuinely exercise the ProcessRunner -> ParseJson wiring.
    [Fact]
    public async Task InspectAsyncParsesRealProcessOutput()
    {
        var fixturePath = FixturePath("sample-probe-valid.json");
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffprobe-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(stubPath, $"@type \"{fixturePath}\"{Environment.NewLine}");

        try
        {
            var result = await MediaProbe.InspectAsync(
                stubPath,
                mediaFilePath: "unused-because-the-stub-ignores-its-arguments.mp4",
                CancellationToken.None);

            Assert.True(result.HasVideo);
            Assert.True(result.HasAudio);
            Assert.Equal(12.345, result.DurationSeconds, 3);
        }
        finally
        {
            File.Delete(stubPath);
        }
    }
}
