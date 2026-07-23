using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests;

public sealed class MainWindowResolvePlaybackPathTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly MediaLibrary _library;

    public MainWindowResolvePlaybackPathTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");
        _database = new LibraryDatabase(_path);
        _library = new MediaLibrary(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    private MediaRecord CreateReadyMediaWithoutVariant()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var masterJob = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(masterJob.Id, media.Id, "master");
        _library.CompleteMasterJob(masterJob.Id, media.Id, @"C:\lib\media\master\intro.mp4", true, 12.5);
        return _library.Find(media.Id)!;
    }

    [Fact]
    public void LowPowerWithExistingVariantReturnsVariantPath()
    {
        var readyMedia = CreateReadyMediaWithoutVariant();
        var job = _library.EnqueueVariantJob(readyMedia.Id);
        _library.MarkJobRunning(job.Id, readyMedia.Id, "variant_720p");
        _library.CompleteVariantJob(job.Id, readyMedia.Id, @"C:\lib\media\variant720p\intro.mp4");
        var media = _library.Find(readyMedia.Id)!;

        var path = MainWindow.ResolvePlaybackPath(media, lowPowerProfile: true, _library);

        Assert.Equal(@"C:\lib\media\variant720p\intro.mp4", path);
    }

    [Fact]
    public void LowPowerWithoutVariantAndJobAlreadyOptimizingDoesNotEnqueueAgainAndReturnsMaster()
    {
        var readyMedia = CreateReadyMediaWithoutVariant();
        _library.EnqueueVariantJob(readyMedia.Id);
        var mediaBeforeCall = _library.Find(readyMedia.Id)!;
        Assert.Equal("optimizing", mediaBeforeCall.Status);

        var path = MainWindow.ResolvePlaybackPath(mediaBeforeCall, lowPowerProfile: true, _library);

        Assert.Equal(@"C:\lib\media\master\intro.mp4", path);
        Assert.Equal(1, CountVariantJobs(readyMedia.Id));
    }

    private int CountVariantJobs(Guid mediaId)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM ffmpeg_jobs WHERE media_id = $mediaId AND kind = 'variant_720p';";
        command.Parameters.AddWithValue("$mediaId", mediaId.ToString());
        return Convert.ToInt32(command.ExecuteScalar());
    }

    [Fact]
    public void LowPowerWithoutVariantAndMediaReadyEnqueuesVariantJobAndReturnsMaster()
    {
        var readyMedia = CreateReadyMediaWithoutVariant();

        var path = MainWindow.ResolvePlaybackPath(readyMedia, lowPowerProfile: true, _library);

        Assert.Equal(@"C:\lib\media\master\intro.mp4", path);
        var updated = _library.Find(readyMedia.Id)!;
        Assert.Equal("optimizing", updated.Status);
    }

    [Fact]
    public void HighQualityAlwaysReturnsMasterWithoutTouchingAnyJob()
    {
        var readyMedia = CreateReadyMediaWithoutVariant();

        var path = MainWindow.ResolvePlaybackPath(readyMedia, lowPowerProfile: false, _library);

        Assert.Equal(@"C:\lib\media\master\intro.mp4", path);
        var updated = _library.Find(readyMedia.Id)!;
        Assert.Equal("ready", updated.Status);
    }
}
