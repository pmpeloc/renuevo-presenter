using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Ffmpeg;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Ffmpeg;

public sealed class MediaNormalizationQueueTests : IDisposable
{
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan PollStep = TimeSpan.FromMilliseconds(25);
    private static readonly TimeSpan TestGuardDuration = TimeSpan.FromSeconds(5);

    private readonly string _dbPath;
    private readonly LibraryDatabase _database;
    private readonly MediaLibrary _library;
    private readonly string _mediaRoot;
    private readonly List<string> _tempStubs = [];
    private readonly List<MediaNormalizationQueue> _queues = [];

    public MediaNormalizationQueueTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");
        _database = new LibraryDatabase(_dbPath);
        _library = new MediaLibrary(_database);
        _mediaRoot = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-media-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_mediaRoot);
    }

    public void Dispose()
    {
        // Stop every queue's background loop before tearing down the database it reads from -
        // otherwise the loop can race Dispose() and observe a closed SqliteConnection.
        foreach (var queue in _queues)
        {
            queue.Dispose();
        }

        _database.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
        if (Directory.Exists(_mediaRoot))
        {
            Directory.Delete(_mediaRoot, recursive: true);
        }

        foreach (var stub in _tempStubs)
        {
            if (File.Exists(stub))
            {
                File.Delete(stub);
            }
        }
    }

    private MediaNormalizationQueue CreateQueue(string ffmpegExecutablePath, string ffprobeExecutablePath)
    {
        var queue = new MediaNormalizationQueue(_library, _mediaRoot, ffmpegExecutablePath, ffprobeExecutablePath);
        _queues.Add(queue);
        return queue;
    }

    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    // Same technique as MediaImporterTests/MediaProbeTests: a throwaway .cmd stub that ignores
    // whatever arguments MediaNormalizationQueue builds for it and always types a fixture, so
    // ffprobe's real flags never need to reach a real ffprobe.
    private string CreateFfprobeStub(string fixtureName)
    {
        var fixturePath = FixturePath(fixtureName);
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffprobe-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(stubPath, $"@type \"{fixturePath}\"{Environment.NewLine}");
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    private string TmpDirectory(Guid mediaId) => Path.Combine(_mediaRoot, "tmp", mediaId.ToString());

    // Smallest possible valid PNG (a single transparent pixel) - real bytes a WPF BitmapImage can
    // decode, same fixture technique as MediaImporterTests.
    private static readonly byte[] ValidPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    // Same shape as EnqueueMasterJob, but for an image original: no ffprobe/ffmpeg pipeline
    // applies to it at all (design section 6), so the staged file keeps the .png extension
    // MediaImporter would have given it instead of .mp4.
    private (MediaRecord Media, MediaJobRecord Job) EnqueueImageMasterJob()
    {
        var media = _library.Create(@"C:\images\fake-original.png");
        var job = _library.EnqueueJob(media.Id, "master");

        var tmpDir = TmpDirectory(media.Id);
        Directory.CreateDirectory(tmpDir);
        File.WriteAllBytes(Path.Combine(tmpDir, "original.png"), ValidPngBytes);

        return (media, job);
    }

    // Enqueues a "master" job the way MediaImporter (Task 5) leaves things: a pending media row,
    // a queued ffmpeg_jobs row, and the copied source sitting at tmp\{mediaId}\original.mp4. This
    // test suite exercises MediaNormalizationQueue's own contract directly, without depending on
    // MediaImporter, so the fixture is reproduced by hand.
    private (MediaRecord Media, MediaJobRecord Job) EnqueueMasterJob(bool createInputFile = true)
    {
        var media = _library.Create(@"C:\videos\fake-original.mp4");
        var job = _library.EnqueueJob(media.Id, "master");

        if (createInputFile)
        {
            var tmpDir = TmpDirectory(media.Id);
            Directory.CreateDirectory(tmpDir);
            File.WriteAllBytes(Path.Combine(tmpDir, "original.mp4"), "pretend-source-bytes"u8.ToArray());
        }

        return (media, job);
    }

    // Enqueues a "variant_720p" job the way it would exist for an already-normalized medium
    // (design section 7): the medium is "ready" with a real master_path on disk, and
    // EnqueueVariantJob has queued the job and flipped media.status to "optimizing". Unlike a
    // "master" job, there is deliberately no tmp\{mediaId}\original.mp4 for this scenario - a
    // variant job's FFmpeg input must be media.MasterPath instead.
    private (MediaRecord Media, MediaJobRecord Job) EnqueueVariantJobOnReadyMedia()
    {
        var media = _library.Create(@"C:\videos\fake-original.mp4");
        var masterJob = _library.EnqueueJob(media.Id, "master");
        var masterDirectory = Path.Combine(_mediaRoot, "master");
        Directory.CreateDirectory(masterDirectory);
        var masterPath = Path.Combine(masterDirectory, $"{media.Id}.mp4");
        File.WriteAllBytes(masterPath, "pretend-master-bytes"u8.ToArray());
        _library.CompleteMasterJob(masterJob.Id, media.Id, masterPath, hasAudio: true, durationSeconds: 12.5);

        var job = _library.EnqueueVariantJob(media.Id);
        return (_library.Find(media.Id)!, job);
    }

    // The fake ffmpeg does not need to understand any of the real ffmpeg flags
    // MediaNormalizationQueue passes it (it ignores its argument list entirely, same technique as
    // the ffprobe stub above) - it just needs to leave a file at the exact output path the queue
    // expects (tmp\{mediaId}\master.mp4), so "copy" from the known input path stands in for a
    // successful normalization without invoking real FFmpeg.
    private string CreateFfmpegCopyStub(Guid mediaId)
    {
        var tmpDir = TmpDirectory(mediaId);
        var inputPath = Path.Combine(tmpDir, "original.mp4");
        var outputPath = Path.Combine(tmpDir, "master.mp4");
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffmpeg-copy-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(stubPath, $"@copy \"{inputPath}\" \"{outputPath}\" >nul{Environment.NewLine}");
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    // Copies from whatever path lands at argument position 3 (BuildVariantArguments' argument
    // order is "-y" "-i" <input> ..., so %1=-y %2=-i %3=<input>) to the variant job's expected
    // temp output path (tmp\{mediaId}\variant.mp4). If the queue mistakenly built the input path
    // as tmp\{mediaId}\original.mp4 - which does not exist for an already-normalized medium -
    // instead of media.MasterPath, the copy source will not exist and the whole job fails instead
    // of completing, which is exactly the distinction ProcessesVariantJobUsingMasterAsSource needs
    // to catch.
    private string CreateFfmpegVariantCopyStub(Guid mediaId)
    {
        var outputPath = Path.Combine(TmpDirectory(mediaId), "variant.mp4");
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffmpeg-variant-copy-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(stubPath, $"@copy \"%3\" \"{outputPath}\" >nul{Environment.NewLine}");
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    // Ignores its arguments and just runs long enough for a test to observe the job mid-flight
    // and cancel it, same "ping" technique ProcessRunnerTests uses instead of "timeout" (which
    // errors immediately without a real console attached to redirected standard input).
    private string CreateSlowFfmpegStub()
    {
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffmpeg-slow-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(stubPath, $"@ping -n 31 127.0.0.1 >nul{Environment.NewLine}");
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    // Handles both FFmpeg invocations a video master job now makes: the master copy (while
    // tmp\{mediaId}\original.mp4 still exists) and, after that succeeds, the thumbnail extraction
    // (by then original.mp4 is gone, but the just-completed master file at its final location
    // exists, so that branch runs instead) - resolved generically by which input exists, since a
    // fake ffmpeg can't otherwise tell which of the two calls it's being invoked for.
    private string CreateFfmpegCopyAndThumbnailStub(Guid mediaId)
    {
        var tmpDir = TmpDirectory(mediaId);
        var inputPath = Path.Combine(tmpDir, "original.mp4");
        var outputPath = Path.Combine(tmpDir, "master.mp4");
        var finalMasterPath = Path.Combine(_mediaRoot, "master", $"{mediaId}.mp4");
        var thumbnailPath = Path.Combine(_mediaRoot, "thumbnails", $"{mediaId}.jpg");
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffmpeg-thumb-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(
            stubPath,
            $"""
            @if exist "{inputPath}" copy "{inputPath}" "{outputPath}" >nul
            @if exist "{finalMasterPath}" copy "{finalMasterPath}" "{thumbnailPath}" >nul
            @exit /b 0
            """);
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    // Same master-copy step as above, but the second (thumbnail) invocation fails instead of
    // producing a file - simulates FFmpeg failing on the thumbnail-only step specifically.
    private string CreateFfmpegCopyThenFailThumbnailStub(Guid mediaId)
    {
        var tmpDir = TmpDirectory(mediaId);
        var inputPath = Path.Combine(tmpDir, "original.mp4");
        var outputPath = Path.Combine(tmpDir, "master.mp4");
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffmpeg-thumb-fail-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(
            stubPath,
            $"""
            @if exist "{inputPath}" copy "{inputPath}" "{outputPath}" >nul && exit /b 0
            @exit /b 1
            """);
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    // Ignores its arguments and exits with a non-zero code, simulating an FFmpeg failure.
    private string CreateFailingFfmpegStub()
    {
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffmpeg-fail-{Guid.NewGuid():N}.cmd");
        File.WriteAllText(stubPath, $"@exit /b 1{Environment.NewLine}");
        _tempStubs.Add(stubPath);
        return stubPath;
    }

    private string ReadJobState(Guid jobId)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = "SELECT state FROM ffmpeg_jobs WHERE id = $id;";
            command.Parameters.AddWithValue("$id", jobId.ToString());
            return (string)command.ExecuteScalar()!;
        }
    }

    // Forces MediaLibrary.FailJob's own DB write to throw a real SqliteException the instant it
    // tries to move the given job to 'failed' - a genuine SQLite failure (RAISE(ABORT, ...) from
    // a trigger), not a mock, and deterministic (no lock-contention timing to get right). This
    // reproduces the review finding: FailAndCleanUp -> _library.FailJob(...) is itself a DB write
    // that can throw, and that throw must not be able to escape ProcessJobAsync/RunLoopAsync and
    // permanently kill the background loop. Scoped to a single job id so other jobs' FailJob
    // calls are unaffected and can be used as the "did the loop keep going?" signal.
    private void ForceFailJobToThrow(Guid jobId)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = $"""
                CREATE TRIGGER force_fail_job_error_{jobId:N}
                BEFORE UPDATE OF state ON ffmpeg_jobs
                WHEN NEW.id = '{jobId}' AND NEW.state = 'failed'
                BEGIN
                    SELECT RAISE(ABORT, 'test-forced-db-failure');
                END;
                """;
            command.ExecuteNonQuery();
        }
    }

    private int ReadJobAttempts(Guid jobId)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = "SELECT attempts FROM ffmpeg_jobs WHERE id = $id;";
            command.Parameters.AddWithValue("$id", jobId.ToString());
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.Elapsed > timeout)
            {
                Assert.Fail($"Condition was not met within {timeout}.");
            }

            await Task.Delay(PollStep);
        }
    }

    [Fact]
    public async Task DoesNotStartAnyJobWhileAnOutputIsOpen()
    {
        var (media, job) = EnqueueMasterJob(createInputFile: false);
        var stubPath = CreateFfmpegCopyStub(media.Id);
        var probeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(stubPath, probeStub);

        queue.NotifyOutputsChanged(true);
        await Task.Delay(ShortWait);

        Assert.Equal("queued", ReadJobState(job.Id));
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));
    }

    [Fact]
    public async Task ProcessesQueuedJobWhenNoOutputIsOpen()
    {
        var (media, job) = EnqueueMasterJob();
        var ffmpegStub = CreateFfmpegCopyStub(media.Id);
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "done", TestGuardDuration);

        var updated = _library.Find(media.Id)!;
        Assert.Equal("ready", updated.Status);
        Assert.NotNull(updated.MasterPath);
        Assert.True(File.Exists(updated.MasterPath));
        Assert.Equal(Path.Combine(_mediaRoot, "master", $"{media.Id}.mp4"), updated.MasterPath);
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));
    }

    [Fact]
    public async Task ProcessesVariantJobUsingMasterAsSource()
    {
        var (media, job) = EnqueueVariantJobOnReadyMedia();
        var ffmpegStub = CreateFfmpegVariantCopyStub(media.Id);
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "done", TestGuardDuration);

        var updated = _library.Find(media.Id)!;
        Assert.Equal("ready", updated.Status);
        Assert.NotNull(updated.Variant720pPath);
        Assert.True(File.Exists(updated.Variant720pPath));
        Assert.Equal(Path.Combine(_mediaRoot, "variant-720p", $"{media.Id}.mp4"), updated.Variant720pPath);
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));
    }

    [Fact]
    public async Task CancelsVariantJobImmediatelyWhenAnOutputOpens()
    {
        var (media, job) = EnqueueVariantJobOnReadyMedia();
        var ffmpegStub = CreateSlowFfmpegStub();
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "running", TestGuardDuration);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        queue.NotifyOutputsChanged(true);

        await WaitUntilAsync(() => ReadJobState(job.Id) == "queued", TestGuardDuration);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(2),
            $"Cancellation took too long: {stopwatch.Elapsed}.");
        Assert.Equal(0, ReadJobAttempts(job.Id));
        // Unlike a "master" job's cancellation (which reverts media.status to "pending"), a
        // variant job's medium already had a usable master before this job started - cancelling
        // it must revert to "ready", not "pending".
        Assert.Equal("ready", _library.Find(media.Id)!.Status);
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));
    }

    [Fact]
    public async Task CancelsRunningJobImmediatelyWhenAnOutputOpens()
    {
        var (media, job) = EnqueueMasterJob();
        var ffmpegStub = CreateSlowFfmpegStub();
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "running", TestGuardDuration);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        queue.NotifyOutputsChanged(true);

        await WaitUntilAsync(() => ReadJobState(job.Id) == "queued", TestGuardDuration);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(2),
            $"Cancellation took too long: {stopwatch.Elapsed}.");
        Assert.Equal(0, ReadJobAttempts(job.Id));
        Assert.Equal("pending", _library.Find(media.Id)!.Status);
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));
    }

    [Fact]
    public async Task MarksJobFailedWhenFfmpegExitsWithError()
    {
        var (media, job) = EnqueueMasterJob();
        var ffmpegStub = CreateFailingFfmpegStub();
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "failed", TestGuardDuration);

        var updated = _library.Find(media.Id)!;
        Assert.Equal("failed", updated.Status);
        Assert.False(string.IsNullOrWhiteSpace(updated.ErrorMessage));
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));
    }

    // Task 5's review gap: MediaImporter's DB writes and its final Directory.Move to
    // tmp\{mediaId}\ are not perfectly atomic, so in a rare failure window a queued/master job
    // could exist with no corresponding tmp\{mediaId}\original.mp4 on disk. The queue must fail
    // that job cleanly instead of crashing or hanging on it.
    [Fact]
    public async Task FailsJobCleanlyWhenExpectedInputFileIsMissing()
    {
        var (media, job) = EnqueueMasterJob(createInputFile: false);
        var ffmpegStub = CreateFfmpegCopyStub(media.Id);
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "failed", TestGuardDuration);

        var updated = _library.Find(media.Id)!;
        Assert.Equal("failed", updated.Status);
        Assert.False(string.IsNullOrWhiteSpace(updated.ErrorMessage));
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));
    }

    [Fact]
    public async Task ProcessesNextJobAfterAPreviousJobEvenWhenAnotherWasSkippedWhileOutputOpen()
    {
        // Confirms jobs are never processed in parallel and none are lost: enqueue two jobs while
        // an output is open, then close it and confirm both finish, one after the other.
        var (mediaA, jobA) = EnqueueMasterJob();
        var (mediaB, jobB) = EnqueueMasterJob();
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");

        // A single fake ffmpeg cannot know which media id it's being invoked for (the stub
        // ignores its arguments, same technique as every other stub in this file), so this one
        // just copies both jobs' input to output unconditionally on every invocation. That is
        // harmless: each job's own tmp\{mediaId}\ directory only exists for that job, and by the
        // time either job runs, both original.mp4 files are already in place (created up front by
        // EnqueueMasterJob), so both copies always succeed regardless of invocation order.
        var stubPath = Path.Combine(Path.GetTempPath(), $"fake-ffmpeg-multi-{Guid.NewGuid():N}.cmd");
        var tmpA = TmpDirectory(mediaA.Id);
        var tmpB = TmpDirectory(mediaB.Id);
        File.WriteAllText(
            stubPath,
            $"""
            @copy "{Path.Combine(tmpA, "original.mp4")}" "{Path.Combine(tmpA, "master.mp4")}" >nul 2>nul
            @copy "{Path.Combine(tmpB, "original.mp4")}" "{Path.Combine(tmpB, "master.mp4")}" >nul 2>nul
            @exit /b 0
            """);
        _tempStubs.Add(stubPath);

        var queue = CreateQueue(stubPath, ffprobeStub);

        queue.NotifyOutputsChanged(true);
        await Task.Delay(ShortWait);
        Assert.Equal("queued", ReadJobState(jobA.Id));
        Assert.Equal("queued", ReadJobState(jobB.Id));

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(jobA.Id) == "done" && ReadJobState(jobB.Id) == "done", TestGuardDuration);

        Assert.Equal("ready", _library.Find(mediaA.Id)!.Status);
        Assert.Equal("ready", _library.Find(mediaB.Id)!.Status);
    }

    // Review finding on RunLoopAsync: it wraps only NextQueuedJob() in try/catch, so an
    // unexpected exception from ProcessJobAsync (including from its own failure-handling path,
    // e.g. FailJob's DB write throwing) escapes, faults the loop task, and silently stops the
    // queue from processing ANY future job for the rest of the process's lifetime. This test
    // forces jobA's FailJob call to throw a real SqliteException, then asserts a second,
    // unrelated job still gets processed afterwards - proving the loop survived.
    [Fact]
    public async Task KeepsProcessingSubsequentJobsAfterAJobsFailureHandlingItselfThrows()
    {
        var (mediaA, jobA) = EnqueueMasterJob();
        var (mediaB, jobB) = EnqueueMasterJob();
        ForceFailJobToThrow(jobA.Id);

        var ffmpegStub = CreateFailingFfmpegStub();
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);

        // jobA's own FailJob call is forced to throw (via the trigger above); jobB shares the
        // same failing ffmpeg stub but is not covered by the trigger, so it can reach a normal
        // terminal 'failed' state only if the loop kept running after jobA's DB write threw.
        await WaitUntilAsync(() => ReadJobState(jobB.Id) == "failed", TestGuardDuration);

        Assert.Equal("failed", _library.Find(mediaB.Id)!.Status);
    }

    [Fact]
    public async Task GeneratesVideoThumbnailAfterMasterCompletes()
    {
        var (media, job) = EnqueueMasterJob();
        var ffmpegStub = CreateFfmpegCopyAndThumbnailStub(media.Id);
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "done", TestGuardDuration);

        var expectedThumbnailPath = Path.Combine(_mediaRoot, "thumbnails", $"{media.Id}.jpg");
        await WaitUntilAsync(() => File.Exists(expectedThumbnailPath), TestGuardDuration);
        await WaitUntilAsync(() => _library.Find(media.Id)!.ThumbnailPath == expectedThumbnailPath, TestGuardDuration);
    }

    [Fact]
    public async Task ThumbnailFailureDoesNotFailTheMasterJob()
    {
        var (media, job) = EnqueueMasterJob();
        var ffmpegStub = CreateFfmpegCopyThenFailThumbnailStub(media.Id);
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "done", TestGuardDuration);
        await Task.Delay(ShortWait);

        var updated = _library.Find(media.Id)!;
        Assert.Equal("ready", updated.Status);
        Assert.Null(updated.ThumbnailPath);
    }

    [Fact]
    public async Task ProcessesImageMasterJobWithoutInvokingFfmpegAndGeneratesThumbnail()
    {
        var (media, job) = EnqueueImageMasterJob();
        // Images skip FFmpeg entirely (design section 6): a stub that always fails proves it's
        // genuinely never invoked for this job - if it were, the job would end up "failed", not
        // "done".
        var ffmpegStub = CreateFailingFfmpegStub();
        var ffprobeStub = CreateFfprobeStub("sample-probe-valid.json");
        var queue = CreateQueue(ffmpegStub, ffprobeStub);

        queue.NotifyOutputsChanged(false);
        await WaitUntilAsync(() => ReadJobState(job.Id) == "done", TestGuardDuration);

        var updated = _library.Find(media.Id)!;
        Assert.Equal("ready", updated.Status);
        Assert.False(updated.HasAudio);
        Assert.Equal(0, updated.DurationSeconds);
        Assert.NotNull(updated.MasterPath);
        Assert.EndsWith(".png", updated.MasterPath);
        Assert.True(File.Exists(updated.MasterPath));
        Assert.False(Directory.Exists(TmpDirectory(media.Id)));

        var expectedThumbnailPath = Path.Combine(_mediaRoot, "thumbnails", $"{media.Id}.jpg");
        // Poll on the DB write, not just File.Exists: File.Create makes the (still-empty) file
        // visible before GenerateImageThumbnail's subsequent SetThumbnail call finishes, so
        // asserting on File.Exists alone races the DB write under load.
        await WaitUntilAsync(() => _library.Find(media.Id)!.ThumbnailPath == expectedThumbnailPath, TestGuardDuration);
    }

    [Fact]
    public void BuildThumbnailArgumentsMatchesDesignSection6()
    {
        var arguments = MediaNormalizationQueue.BuildThumbnailArguments("input.mp4", "output.jpg").ToList();

        var seekFlagIndex = arguments.IndexOf("-ss");
        Assert.True(seekFlagIndex >= 0, "Expected \"-ss\" to be present in the FFmpeg thumbnail arguments.");
        Assert.Equal("1", arguments[seekFlagIndex + 1]);

        var framesFlagIndex = arguments.IndexOf("-frames:v");
        Assert.True(framesFlagIndex >= 0, "Expected \"-frames:v\" to be present in the FFmpeg thumbnail arguments.");
        Assert.Equal("1", arguments[framesFlagIndex + 1]);

        var scaleFlagIndex = arguments.IndexOf("-vf");
        Assert.True(scaleFlagIndex >= 0, "Expected \"-vf\" to be present in the FFmpeg thumbnail arguments.");
        Assert.Equal("scale=320:-1", arguments[scaleFlagIndex + 1]);
    }

    [Fact]
    public void BuildMasterArgumentsIncludesExplicitBitrate()
    {
        // Design section 8 (corrected 2026-07-23): h264_mf without an explicit -b:v falls back to
        // a very low default (~250 kbps measured on a real 1080p30 master), producing visible
        // macroblocking. -b:v 6M must be present, right after -c:v h264_mf per the corrected spec.
        var arguments = MediaNormalizationQueue.BuildMasterArguments("input.mp4", "output.mp4");

        var bitrateFlagIndex = arguments.ToList().IndexOf("-b:v");
        Assert.True(bitrateFlagIndex >= 0, "Expected \"-b:v\" to be present in the FFmpeg master arguments.");
        Assert.Equal("6M", arguments[bitrateFlagIndex + 1]);
    }

    [Fact]
    public void BuildVariantArgumentsMatchesDesignSection8()
    {
        // Design section 8, "FFmpeg — variante 720p" (post-3A spec correction): scale to 1280x720
        // and an explicit -b:v 3M, for the same h264_mf-default-bitrate reason as the master's own
        // -b:v 6M.
        var arguments = MediaNormalizationQueue.BuildVariantArguments("master.mp4", "output.mp4").ToList();

        var scaleFlagIndex = arguments.IndexOf("-vf");
        Assert.True(scaleFlagIndex >= 0, "Expected \"-vf\" to be present in the FFmpeg variant arguments.");
        Assert.Equal("scale=1280:720:force_original_aspect_ratio=decrease", arguments[scaleFlagIndex + 1]);

        var bitrateFlagIndex = arguments.IndexOf("-b:v");
        Assert.True(bitrateFlagIndex >= 0, "Expected \"-b:v\" to be present in the FFmpeg variant arguments.");
        Assert.Equal("3M", arguments[bitrateFlagIndex + 1]);

        var inputFlagIndex = arguments.IndexOf("-i");
        Assert.Equal("master.mp4", arguments[inputFlagIndex + 1]);
    }
}
