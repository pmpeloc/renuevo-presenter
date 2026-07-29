using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Ffmpeg;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Ffmpeg;

public sealed class MediaImporterTests : IDisposable
{
    private readonly string _dbPath;
    private readonly LibraryDatabase _database;
    private readonly MediaLibrary _library;
    private readonly string _mediaRoot;
    private readonly List<string> _tempFiles = [];
    private readonly List<string> _tempStubs = [];

    public MediaImporterTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");
        _database = new LibraryDatabase(_dbPath);
        _library = new MediaLibrary(_database);
        _mediaRoot = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-media-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_mediaRoot);
    }

    public void Dispose()
    {
        _database.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
        if (Directory.Exists(_mediaRoot))
        {
            Directory.Delete(_mediaRoot, recursive: true);
        }

        foreach (var file in _tempFiles)
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }

        foreach (var stub in _tempStubs)
        {
            if (File.Exists(stub))
            {
                File.Delete(stub);
            }
        }
    }

    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    // Same pattern as MediaProbeTests.InspectAsyncParsesRealProcessOutput: cmd.exe can't be
    // pointed at directly once ffprobe-style flags are prepended, so we stand up a throwaway
    // .cmd stub that ignores its arguments and always types a fixture.
    private string CreateFfprobeStub(string fixtureName)
    {
        var fixturePath = FixturePath(fixtureName);
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffprobe-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(stubPath, $"@type \"{fixturePath}\"{Environment.NewLine}");
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    private string CreateSourceFile(byte[] content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-source-{Guid.NewGuid():N}.mp4");
        File.WriteAllBytes(path, content);
        _tempFiles.Add(path);
        return path;
    }

    // Smallest possible valid PNG (a single transparent pixel) - real bytes a WPF BitmapImage can
    // decode, not a stub, so ValidateImage exercises the actual decoder.
    private static readonly byte[] ValidPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private string CreateImageSourceFile(byte[] content, string extension = ".png")
    {
        var path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-source-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, content);
        _tempFiles.Add(path);
        return path;
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private string TmpRoot => Path.Combine(_mediaRoot, "tmp");

    private bool TmpRootHasOrphans() =>
        Directory.Exists(TmpRoot) && Directory.EnumerateFileSystemEntries(TmpRoot).Any();

    [Fact]
    public async Task ImportAsyncRejectsFilesOverSizeLimit()
    {
        // Simulate a file over the 2 GB limit via SetLength on a sparse file, without actually
        // writing 2 GB of real data to disk.
        var oversizedPath = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-oversized-{Guid.NewGuid():N}.mp4");
        _tempFiles.Add(oversizedPath);
        using (var stream = new FileStream(oversizedPath, FileMode.CreateNew))
        {
            stream.SetLength(MediaImporter.MaxSourceSizeBytes + 1);
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => MediaImporter.ImportAsync(
            _library,
            oversizedPath,
            _mediaRoot,
            ffprobeExecutablePath: "unused-because-size-check-happens-first",
            CancellationToken.None));

        Assert.Empty(_library.List());
        Assert.False(TmpRootHasOrphans());
    }

    [Fact]
    public async Task ImportAsyncRejectsInvalidMediaAndCleansUpTemp()
    {
        var sourcePath = CreateSourceFile("this is plain text, not a real video"u8.ToArray());
        var stubPath = CreateFfprobeStub("sample-probe-invalid.json");

        await Assert.ThrowsAsync<FormatException>(() => MediaImporter.ImportAsync(
            _library, sourcePath, _mediaRoot, stubPath, CancellationToken.None));

        Assert.Empty(_library.List());
        Assert.False(TmpRootHasOrphans());
    }

    [Fact]
    public async Task ImportAsyncCleansUpTempWhenSourceIsReadOnlyAndMediaIsInvalid()
    {
        // File.Copy preserves the source file's attributes onto the copy, so a ReadOnly source
        // (routine on Windows for files coming from USB drives, DVDs, network shares, or
        // extracted archives) yields a ReadOnly staged copy under tmp\{scratchId}\original.mp4.
        // Directory.Delete(recursive: true) must still be able to remove it.
        var sourcePath = CreateSourceFile("this is plain text, not a real video"u8.ToArray());
        File.SetAttributes(sourcePath, File.GetAttributes(sourcePath) | FileAttributes.ReadOnly);
        try
        {
            var stubPath = CreateFfprobeStub("sample-probe-invalid.json");

            await Assert.ThrowsAsync<FormatException>(() => MediaImporter.ImportAsync(
                _library, sourcePath, _mediaRoot, stubPath, CancellationToken.None));

            Assert.Empty(_library.List());
            Assert.False(TmpRootHasOrphans());
        }
        finally
        {
            // Clear ReadOnly so the test's own temp-file cleanup (Dispose) can delete it.
            File.SetAttributes(sourcePath, File.GetAttributes(sourcePath) & ~FileAttributes.ReadOnly);
        }
    }

    [Fact]
    public async Task ImportAsyncCreatesPendingMediaAndQueuedJobOnSuccess()
    {
        var sourcePath = CreateSourceFile("pretend-video-bytes"u8.ToArray());
        var stubPath = CreateFfprobeStub("sample-probe-valid.json");

        var record = await MediaImporter.ImportAsync(_library, sourcePath, _mediaRoot, stubPath, CancellationToken.None);

        Assert.Equal("pending", record.Status);
        Assert.Equal(sourcePath, record.OriginalPath);

        var job = _library.NextQueuedJob();
        Assert.NotNull(job);
        Assert.Equal(record.Id, job!.MediaId);
        Assert.Equal("master", job.Kind);
        Assert.Equal("queued", job.State);

        // Documents the resolution of the brief's open question: the copy is left in place
        // under the *real* media id so MediaNormalizationQueue (Task 6) can pick it up directly
        // instead of copying the source a second time.
        var expectedCopyPath = Path.Combine(_mediaRoot, "tmp", record.Id.ToString(), "original.mp4");
        Assert.True(File.Exists(expectedCopyPath));
    }

    [Fact]
    public async Task ImportAsyncAcceptsImageAndStagesWithOriginalExtension()
    {
        var sourcePath = CreateImageSourceFile(ValidPngBytes);

        var record = await MediaImporter.ImportAsync(
            _library, sourcePath, _mediaRoot, ffprobeExecutablePath: "unused-because-images-skip-ffprobe", CancellationToken.None);

        Assert.Equal("pending", record.Status);

        var job = _library.NextQueuedJob();
        Assert.NotNull(job);
        Assert.Equal(record.Id, job!.MediaId);
        Assert.Equal("master", job.Kind);

        var expectedCopyPath = Path.Combine(_mediaRoot, "tmp", record.Id.ToString(), "original.png");
        Assert.True(File.Exists(expectedCopyPath));
    }

    [Fact]
    public async Task ImportAsyncRejectsInvalidImageAndCleansUpTemp()
    {
        var sourcePath = CreateImageSourceFile("this is plain text, not a real image"u8.ToArray());

        await Assert.ThrowsAsync<FormatException>(() => MediaImporter.ImportAsync(
            _library, sourcePath, _mediaRoot, ffprobeExecutablePath: "unused-because-images-skip-ffprobe", CancellationToken.None));

        Assert.Empty(_library.List());
        Assert.False(TmpRootHasOrphans());
    }

    [Fact]
    public async Task ImportAsyncNeverReopensOrModifiesTheOriginalFile()
    {
        // Success path.
        var content = "content that must survive import untouched"u8.ToArray();
        var sourcePath = CreateSourceFile(content);
        var hashBefore = HashFile(sourcePath);
        var validStub = CreateFfprobeStub("sample-probe-valid.json");

        await MediaImporter.ImportAsync(_library, sourcePath, _mediaRoot, validStub, CancellationToken.None);

        Assert.True(File.Exists(sourcePath));
        Assert.Equal(content, File.ReadAllBytes(sourcePath));
        Assert.Equal(hashBefore, HashFile(sourcePath));

        // Failure path (brief: verify the original survives "éxito o falla").
        var failureContent = "not really a video"u8.ToArray();
        var failureSourcePath = CreateSourceFile(failureContent);
        var failureHashBefore = HashFile(failureSourcePath);
        var invalidStub = CreateFfprobeStub("sample-probe-invalid.json");

        await Assert.ThrowsAsync<FormatException>(() => MediaImporter.ImportAsync(
            _library, failureSourcePath, _mediaRoot, invalidStub, CancellationToken.None));

        Assert.True(File.Exists(failureSourcePath));
        Assert.Equal(failureContent, File.ReadAllBytes(failureSourcePath));
        Assert.Equal(failureHashBefore, HashFile(failureSourcePath));
    }
}
