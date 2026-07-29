using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

public sealed class MediaLibraryTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly MediaLibrary _library;

    public MediaLibraryTests()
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

    [Fact]
    public void CreateAssignsIdAndPendingStatus()
    {
        var record = _library.Create(@"C:\videos\intro.mp4");

        Assert.NotEqual(Guid.Empty, record.Id);
        Assert.Equal(@"C:\videos\intro.mp4", record.OriginalPath);
        Assert.Equal("pending", record.Status);
        Assert.Null(record.MasterPath);
        Assert.Null(record.Variant720pPath);
        Assert.False(record.HasAudio);
        Assert.Null(record.DurationSeconds);
        Assert.Null(record.ErrorMessage);
        Assert.Null(record.ThumbnailPath);
        Assert.Null(record.DeletedAt);
    }

    [Fact]
    public void SetThumbnailPersistsPath()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");

        _library.SetThumbnail(media.Id, @"C:\lib\media\thumbnails\intro.jpg");

        Assert.Equal(@"C:\lib\media\thumbnails\intro.jpg", _library.Find(media.Id)!.ThumbnailPath);
    }

    [Fact]
    public void EnqueueJobCreatesQueuedJobLinkedToMedia()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");

        var job = _library.EnqueueJob(media.Id, "master");

        Assert.NotEqual(Guid.Empty, job.Id);
        Assert.Equal(media.Id, job.MediaId);
        Assert.Equal("master", job.Kind);
        Assert.Equal("queued", job.State);
        Assert.Equal(0, job.Attempts);
    }

    [Fact]
    public void NextQueuedJobReturnsOldestByCreationOrder()
    {
        Assert.Null(_library.NextQueuedJob());

        var mediaA = _library.Create(@"C:\videos\a.mp4");
        var jobA = _library.EnqueueJob(mediaA.Id, "master");

        var mediaB = _library.Create(@"C:\videos\b.mp4");
        // Force a distinct, later created_at so ordering is unambiguous regardless of clock resolution.
        using (var backdate = _database.Connection.CreateCommand())
        {
            backdate.CommandText = "UPDATE ffmpeg_jobs SET created_at = $createdAt WHERE id = $id;";
            backdate.Parameters.AddWithValue("$createdAt", DateTimeOffset.UtcNow.AddSeconds(-10).ToString("o"));
            backdate.Parameters.AddWithValue("$id", jobA.Id.ToString());
            backdate.ExecuteNonQuery();
        }
        var jobB = _library.EnqueueJob(mediaB.Id, "master");

        var next = _library.NextQueuedJob();

        Assert.NotNull(next);
        Assert.Equal(jobA.Id, next!.Id);
        Assert.NotEqual(jobB.Id, next.Id);
    }

    [Fact]
    public void MarkJobRunningUpdatesJobStateAndMediaStatus()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var job = _library.EnqueueJob(media.Id, "master");

        _library.MarkJobRunning(job.Id, media.Id, "master");

        Assert.Equal("running", ReadJobState(job.Id));
        Assert.Equal("processing", _library.Find(media.Id)!.Status);
    }

    private string ReadJobState(Guid jobId)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = "SELECT state FROM ffmpeg_jobs WHERE id = $id;";
        command.Parameters.AddWithValue("$id", jobId.ToString());
        return (string)command.ExecuteScalar()!;
    }

    [Fact]
    public void CompleteMasterJobUpdatesJobAndMedia()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var job = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(job.Id, media.Id, "master");

        _library.CompleteMasterJob(job.Id, media.Id, @"C:\lib\media\master\intro.mp4", true, 12.5);

        var updated = _library.Find(media.Id)!;
        Assert.Equal("ready", updated.Status);
        Assert.Equal(@"C:\lib\media\master\intro.mp4", updated.MasterPath);
        Assert.True(updated.HasAudio);
        Assert.Equal(12.5, updated.DurationSeconds);
        Assert.Equal("done", ReadJobState(job.Id));
    }

    [Fact]
    public void FailJobSetsErrorOnJobAndMedia()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var job = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(job.Id, media.Id, "master");

        _library.FailJob(job.Id, media.Id, "master", "códec de video no soportado");

        var updated = _library.Find(media.Id)!;
        Assert.Equal("failed", updated.Status);
        Assert.Equal("códec de video no soportado", updated.ErrorMessage);
        Assert.Equal("failed", ReadJobState(job.Id));
    }

    [Fact]
    public void RequeueInterruptedJobResetsWithoutIncrementingAttempts()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var job = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(job.Id, media.Id, "master");

        _library.RequeueInterruptedJob(job.Id, media.Id, "master");

        Assert.Equal("queued", ReadJobState(job.Id));
        Assert.Equal(0, ReadJobAttempts(job.Id));
        Assert.Equal("pending", _library.Find(media.Id)!.Status);
    }

    private int ReadJobAttempts(Guid jobId)
    {
        using var command = _database.Connection.CreateCommand();
        command.CommandText = "SELECT attempts FROM ffmpeg_jobs WHERE id = $id;";
        command.Parameters.AddWithValue("$id", jobId.ToString());
        return Convert.ToInt32(command.ExecuteScalar());
    }

    [Fact]
    public void EnqueueVariantJobSetsOptimizingImmediately()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var masterJob = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(masterJob.Id, media.Id, "master");
        _library.CompleteMasterJob(masterJob.Id, media.Id, @"C:\lib\media\master\intro.mp4", true, 12.5);

        var job = _library.EnqueueVariantJob(media.Id);

        Assert.NotEqual(Guid.Empty, job.Id);
        Assert.Equal(media.Id, job.MediaId);
        Assert.Equal("variant_720p", job.Kind);
        Assert.Equal("queued", job.State);
        Assert.Equal(0, job.Attempts);
        Assert.Equal("optimizing", _library.Find(media.Id)!.Status);
    }

    [Fact]
    public void CompleteVariantJobSetsVariantPathAndKeepsMediaReady()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var masterJob = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(masterJob.Id, media.Id, "master");
        _library.CompleteMasterJob(masterJob.Id, media.Id, @"C:\lib\media\master\intro.mp4", true, 12.5);
        var job = _library.EnqueueVariantJob(media.Id);
        _library.MarkJobRunning(job.Id, media.Id, "variant_720p");

        _library.CompleteVariantJob(job.Id, media.Id, @"C:\lib\media\variant720p\intro.mp4");

        var updated = _library.Find(media.Id)!;
        Assert.Equal(@"C:\lib\media\variant720p\intro.mp4", updated.Variant720pPath);
        Assert.Equal("ready", updated.Status);
        Assert.Null(updated.ErrorMessage);
        Assert.Equal("done", ReadJobState(job.Id));
    }

    [Fact]
    public void FailJobOnVariantRevertsToReadyButKeepsMasterUsable()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var masterJob = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(masterJob.Id, media.Id, "master");
        _library.CompleteMasterJob(masterJob.Id, media.Id, @"C:\lib\media\master\intro.mp4", true, 12.5);
        var job = _library.EnqueueVariantJob(media.Id);
        _library.MarkJobRunning(job.Id, media.Id, "variant_720p");

        _library.FailJob(job.Id, media.Id, "variant_720p", "códec de video no soportado");

        var updated = _library.Find(media.Id)!;
        Assert.Equal("ready", updated.Status);
        Assert.Equal(@"C:\lib\media\master\intro.mp4", updated.MasterPath);
        Assert.Null(updated.Variant720pPath);
        Assert.Equal("códec de video no soportado", updated.ErrorMessage);
        Assert.Equal("failed", ReadJobState(job.Id));
    }

    [Fact]
    public void RequeueInterruptedJobOnVariantRevertsToReadyKeepingMaster()
    {
        var media = _library.Create(@"C:\videos\intro.mp4");
        var masterJob = _library.EnqueueJob(media.Id, "master");
        _library.MarkJobRunning(masterJob.Id, media.Id, "master");
        _library.CompleteMasterJob(masterJob.Id, media.Id, @"C:\lib\media\master\intro.mp4", true, 12.5);
        var job = _library.EnqueueVariantJob(media.Id);
        _library.MarkJobRunning(job.Id, media.Id, "variant_720p");

        _library.RequeueInterruptedJob(job.Id, media.Id, "variant_720p");

        Assert.Equal("queued", ReadJobState(job.Id));
        Assert.Equal(0, ReadJobAttempts(job.Id));
        var updated = _library.Find(media.Id)!;
        Assert.Equal("ready", updated.Status);
        Assert.Equal(@"C:\lib\media\master\intro.mp4", updated.MasterPath);
    }

    [Fact]
    public void ListExcludesDeletedMedia()
    {
        var visible = _library.Create(@"C:\videos\visible.mp4");
        var deleted = _library.Create(@"C:\videos\borrado.mp4");

        using (var markDeleted = _database.Connection.CreateCommand())
        {
            markDeleted.CommandText = "UPDATE media SET deleted_at = $deletedAt WHERE id = $id;";
            markDeleted.Parameters.AddWithValue("$deletedAt", DateTimeOffset.UtcNow.ToString("o"));
            markDeleted.Parameters.AddWithValue("$id", deleted.Id.ToString());
            markDeleted.ExecuteNonQuery();
        }

        var results = _library.List();

        Assert.Contains(results, m => m.Id == visible.Id);
        Assert.DoesNotContain(results, m => m.Id == deleted.Id);
    }

    [Fact]
    public void ResetRunningJobsToQueuedRecoversFromCrash()
    {
        // Simulate an interrupted app close: insert a "running" job and a "processing" media
        // directly via raw SQL, bypassing MarkJobRunning, exactly as a crashed process would
        // leave the database (no code path in this session ran MarkJobRunning).
        var media = _library.Create(@"C:\videos\intro.mp4");
        var jobId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using (var insertJob = _database.Connection.CreateCommand())
        {
            insertJob.CommandText = """
                INSERT INTO ffmpeg_jobs (id, media_id, kind, state, attempts, created_at, updated_at)
                VALUES ($id, $mediaId, 'master', 'running', 0, $createdAt, $updatedAt);
                """;
            insertJob.Parameters.AddWithValue("$id", jobId.ToString());
            insertJob.Parameters.AddWithValue("$mediaId", media.Id.ToString());
            insertJob.Parameters.AddWithValue("$createdAt", now.ToString("o"));
            insertJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            insertJob.ExecuteNonQuery();
        }

        using (var markProcessing = _database.Connection.CreateCommand())
        {
            markProcessing.CommandText = "UPDATE media SET status = 'processing', updated_at = $updatedAt WHERE id = $id;";
            markProcessing.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            markProcessing.Parameters.AddWithValue("$id", media.Id.ToString());
            markProcessing.ExecuteNonQuery();
        }

        _library.ResetRunningJobsToQueued();

        Assert.Equal("queued", ReadJobState(jobId));
        Assert.Equal("pending", _library.Find(media.Id)!.Status);
    }

    [Fact]
    public void ResetRunningJobsToQueuedRecoversOptimizingMediaToReady()
    {
        // Simulate an interrupted app close mid-variant-job: insert a "running" variant_720p job
        // and an "optimizing" media directly via raw SQL, exactly as a crashed process would
        // leave the database (no code path in this session ran MarkJobRunning for variants).
        var media = _library.Create(@"C:\videos\intro.mp4");
        var jobId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using (var insertJob = _database.Connection.CreateCommand())
        {
            insertJob.CommandText = """
                INSERT INTO ffmpeg_jobs (id, media_id, kind, state, attempts, created_at, updated_at)
                VALUES ($id, $mediaId, 'variant_720p', 'running', 0, $createdAt, $updatedAt);
                """;
            insertJob.Parameters.AddWithValue("$id", jobId.ToString());
            insertJob.Parameters.AddWithValue("$mediaId", media.Id.ToString());
            insertJob.Parameters.AddWithValue("$createdAt", now.ToString("o"));
            insertJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            insertJob.ExecuteNonQuery();
        }

        using (var markOptimizing = _database.Connection.CreateCommand())
        {
            markOptimizing.CommandText = "UPDATE media SET status = 'optimizing', updated_at = $updatedAt WHERE id = $id;";
            markOptimizing.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            markOptimizing.Parameters.AddWithValue("$id", media.Id.ToString());
            markOptimizing.ExecuteNonQuery();
        }

        _library.ResetRunningJobsToQueued();

        Assert.Equal("queued", ReadJobState(jobId));
        Assert.Equal("ready", _library.Find(media.Id)!.Status);
    }
}
