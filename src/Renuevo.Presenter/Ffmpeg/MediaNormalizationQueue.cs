using System.IO;
using System.Windows.Media.Imaging;
using Renuevo.Presenter.Library;

namespace Renuevo.Presenter.Ffmpeg;

/// <summary>
/// Drives the FFmpeg normalization job queue for <see cref="MediaLibrary"/>, both <c>master</c>
/// and <c>variant_720p</c> jobs: while no projection output is open, it takes the oldest
/// <c>queued</c> job, runs FFmpeg on it (design section 8), validates the result with
/// <see cref="MediaProbe"/>, and moves the result into place. Never runs FFmpeg while an output
/// is open, and never runs two jobs at once — see <see cref="NotifyOutputsChanged"/>.
///
/// No Dispatcher dependency: besides <see cref="MediaLibrary"/>, the file system, and external
/// processes via <see cref="ProcessRunner"/>, its only other touchpoint is decoding/encoding
/// image thumbnails via <see cref="System.Windows.Media.Imaging.BitmapImage"/> with
/// <c>CacheOption=OnLoad</c> plus <c>Freeze()</c>, which - unlike most WPF imaging usage - needs
/// no live Dispatcher. So it is still safe to run its loop on a background thread with no UI
/// thread involved at all.
/// </summary>
public sealed class MediaNormalizationQueue : IDisposable
{
    // How long the background loop waits between polls when idle (no output-open flag flipped,
    // no job to pick up). Short enough that a job starts almost immediately once outputs close,
    // long enough not to spin the CPU.
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    // Design section 8: 15-minute timeout per FFmpeg job.
    private static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(15);

    // Thumbnail extraction is a single frame, not a full re-encode - a much shorter timeout than
    // JobTimeout is enough, and keeps a stuck thumbnail attempt from blocking the queue for long.
    private static readonly TimeSpan ThumbnailTimeout = TimeSpan.FromSeconds(30);

    private readonly MediaLibrary _library;
    private readonly string _mediaRootDirectory;
    private readonly string _ffmpegExecutablePath;
    private readonly string _ffprobeExecutablePath;
    private readonly object _lock = new();
    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly Task _loopTask;

    // Conservative by design: until MainWindow (or a test) explicitly reports the current output
    // state via NotifyOutputsChanged, this class assumes an output *might* be open and never
    // starts FFmpeg. This also avoids a startup race where the background loop could pick up a
    // freshly queued job before the caller gets a chance to make its first NotifyOutputsChanged
    // call. MainWindow reports the real (initially closed) state during its own startup/display
    // refresh, at the same points it already tracks _publicOutput/_stageOutput (design section
    // 12), so this default never blocks real processing in practice.
    private bool _anyOutputOpen = true;

    // Set only while a job's FFmpeg process is in flight, guarded by _lock so
    // NotifyOutputsChanged can cancel it without racing the job's own completion/cleanup.
    private CancellationTokenSource? _currentJobCts;

    public MediaNormalizationQueue(
        MediaLibrary library,
        string mediaRootDirectory,
        string ffmpegExecutablePath,
        string ffprobeExecutablePath)
    {
        _library = library;
        _mediaRootDirectory = mediaRootDirectory;
        _ffmpegExecutablePath = ffmpegExecutablePath;
        _ffprobeExecutablePath = ffprobeExecutablePath;
        _loopTask = Task.Run(() => RunLoopAsync(_shutdownCts.Token));
    }

    public void NotifyOutputsChanged(bool anyOutputOpen)
    {
        CancellationTokenSource? jobToCancel = null;
        lock (_lock)
        {
            _anyOutputOpen = anyOutputOpen;
            if (anyOutputOpen)
            {
                jobToCancel = _currentJobCts;
            }
        }

        // Cancelled outside the lock: ProcessRunner's cancellation registration runs
        // Process.Kill(entireProcessTree: true) synchronously on this call, and it must not be
        // able to block/reenter while _lock is held.
        jobToCancel?.Cancel();
    }

    public void Dispose()
    {
        _shutdownCts.Cancel();
        lock (_lock)
        {
            _currentJobCts?.Cancel();
        }

        try
        {
            _loopTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The loop task only ever ends via cancellation/handled exceptions; nothing to
            // surface here.
        }

        _shutdownCts.Dispose();
    }

    private async Task RunLoopAsync(CancellationToken shutdownToken)
    {
        while (!shutdownToken.IsCancellationRequested)
        {
            bool anyOutputOpen;
            lock (_lock)
            {
                anyOutputOpen = _anyOutputOpen;
            }

            if (anyOutputOpen)
            {
                await DelayOrExit(shutdownToken);
                continue;
            }

            MediaJobRecord? job;
            try
            {
                job = _library.NextQueuedJob();
            }
            catch
            {
                // Most likely the owning LibraryDatabase was disposed (e.g. app shutdown, or a
                // test's Dispose racing this background loop). There is nothing more this loop
                // can safely do without a working library, so it stops quietly instead of
                // spinning on the same failure forever.
                return;
            }

            if (job is null)
            {
                await DelayOrExit(shutdownToken);
                continue;
            }

            try
            {
                await ProcessJobAsync(job, shutdownToken);
            }
            catch (Exception) when (!shutdownToken.IsCancellationRequested)
            {
                // ProcessJobAsync already handles ordinary job failures internally (FFmpeg
                // errors, cancellation, missing input) by recording them via FailJob/
                // RequeueInterruptedJob and returning normally. This catches the case where one
                // of those recording calls is itself what throws (e.g. transient SQLite
                // contention on the shared connection) - an exception that escapes
                // ProcessJobAsync entirely. One job's processing (or failure-handling) blowing up
                // must never permanently kill this loop: design section 5's "cero jobs mientras
                // alguna salida está activa" guarantee is meaningless if the loop itself is dead.
                // Swallow it and retry via NextQueuedJob() on the next iteration. When
                // shutdownToken IS cancelled, skip this catch and let the exception end the loop
                // task - that is Dispose()'s own shutdown path, not a transient error to retry.
                //
                // Back off at the same cadence as idle polling before retrying: if the failure
                // that got swallowed was MarkJobRunning's own write (the first DB write in
                // ProcessJobAsync, before FailJob), the job's state never left 'queued' and
                // NextQueuedJob() would otherwise return the exact same job again immediately,
                // hitting the same throw with zero delay - an unthrottled busy-spin for as long
                // as the underlying contention/failure lasts.
                await DelayOrExit(shutdownToken);
            }
            // Loop again immediately (no delay) to pick up the next queued job without a gap.
        }
    }

    private static async Task DelayOrExit(CancellationToken shutdownToken)
    {
        try
        {
            await Task.Delay(PollInterval, shutdownToken);
        }
        catch (OperationCanceledException)
        {
            // Shutting down; the loop's own while-condition will exit next iteration.
        }
    }

    private async Task ProcessJobAsync(MediaJobRecord job, CancellationToken shutdownToken)
    {
        var jobCts = CancellationTokenSource.CreateLinkedTokenSource(shutdownToken);
        lock (_lock)
        {
            // Re-check under the lock: an output may have opened between the loop's own check
            // and NextQueuedJob() returning. If so, leave the job queued untouched and bail
            // without ever marking it running - it will be picked up again once outputs close.
            if (_anyOutputOpen)
            {
                jobCts.Dispose();
                return;
            }

            _currentJobCts = jobCts;
        }

        var tmpDirectory = Path.Combine(_mediaRootDirectory, "tmp", job.MediaId.ToString());
        var isVariantJob = job.Kind == "variant_720p";

        // "master" jobs read the copy MediaImporter already staged at
        // tmp\{mediaId}\original<ext> (that directory already exists by the time this job is
        // picked up; <ext> matches the original file's own extension - MediaImporter stages
        // images and videos alike this way). "variant_720p" jobs have no such staged input - the
        // medium is already "ready" with a master on disk, so the variant's input is
        // media.MasterPath directly, and this job owns creating tmpDirectory itself to hold its
        // own temp output before the atomic move below.
        string inputPath;
        var outputPath = Path.Combine(tmpDirectory, isVariantJob ? "variant.mp4" : "master.mp4");

        if (isVariantJob)
        {
            Directory.CreateDirectory(tmpDirectory);
            inputPath = _library.Find(job.MediaId)?.MasterPath ?? string.Empty;
        }
        else
        {
            var original = _library.Find(job.MediaId)?.OriginalPath ?? string.Empty;
            var extension = MediaKind.IsImagePath(original) ? Path.GetExtension(original) : ".mp4";
            inputPath = Path.Combine(tmpDirectory, "original" + extension);
        }

        try
        {
            _library.MarkJobRunning(job.Id, job.MediaId, job.Kind);

            // Defensive: for a "master" job, MediaImporter's DB writes and its final
            // Directory.Move to tmp\{mediaId}\ are not perfectly atomic (Task 5 review), so a
            // queued job can in rare cases exist with no corresponding input file on disk. For a
            // "variant_720p" job, an empty/missing MasterPath would mean the medium's own master
            // job never actually completed successfully despite the medium reading "ready" -
            // also a data inconsistency, not something to crash or hang on. Both cases are
            // treated as a normal job failure.
            if (!File.Exists(inputPath))
            {
                FailAndCleanUp(job, tmpDirectory, $"No se encontró el archivo de entrada '{inputPath}' para el trabajo '{job.Id}'.");
                return;
            }

            // Images never touch FFmpeg (design section 6): a master job for one is just staging
            // the copy into its final location, with no re-encode/probe step at all.
            if (!isVariantJob && MediaKind.IsImagePath(inputPath))
            {
                var imageFinalDirectory = Path.Combine(_mediaRootDirectory, "master");
                Directory.CreateDirectory(imageFinalDirectory);
                var imageFinalPath = Path.Combine(imageFinalDirectory, $"{job.MediaId}{Path.GetExtension(inputPath)}");
                File.Copy(inputPath, imageFinalPath, overwrite: true);
                TryDeleteDirectory(tmpDirectory);
                _library.CompleteMasterJob(job.Id, job.MediaId, imageFinalPath, hasAudio: false, durationSeconds: 0);
                GenerateImageThumbnail(job.MediaId, imageFinalPath);
                return;
            }

            var arguments = isVariantJob
                ? BuildVariantArguments(inputPath, outputPath)
                : BuildMasterArguments(inputPath, outputPath);
            var result = await ProcessRunner.RunAsync(_ffmpegExecutablePath, arguments, JobTimeout, jobCts.Token);

            // ProcessRunner.RunAsync can occasionally return a normal (non-throwing) result with
            // a meaningless exit code instead of throwing OperationCanceledException, when the
            // process is killed by our own cancellation-triggered callback right as
            // Process.WaitForExitAsync is completing (a benign race between the "process exited"
            // and "cancellation requested" completion paths). Treat a cancellation that was
            // actually requested as authoritative over whatever exit code came back, whether or
            // not RunAsync happened to throw for it: either way this was a preemption, not a real
            // FFmpeg failure, and must not be reported as one.
            if (jobCts.IsCancellationRequested)
            {
                RequeueAndCleanUp(job, tmpDirectory);
                return;
            }

            if (result.ExitCode != 0)
            {
                FailAndCleanUp(job, tmpDirectory, $"FFmpeg terminó con código {result.ExitCode}. {result.StandardErrorTail}");
                return;
            }

            var probeResult = await MediaProbe.InspectAsync(_ffprobeExecutablePath, outputPath, jobCts.Token);

            if (jobCts.IsCancellationRequested)
            {
                RequeueAndCleanUp(job, tmpDirectory);
                return;
            }

            var finalDirectory = Path.Combine(_mediaRootDirectory, isVariantJob ? "variant-720p" : "master");
            Directory.CreateDirectory(finalDirectory);
            var finalPath = Path.Combine(finalDirectory, $"{job.MediaId}.mp4");
            File.Move(outputPath, finalPath);

            // Same ordering rationale as FailAndCleanUp/RequeueAndCleanUp: outputPath has already
            // been moved out of tmpDirectory above, so it's safe to delete tmpDirectory before
            // recording the terminal 'done' state - closing the same observable-ordering window
            // (a poller on state == "done" must never see the DB flip before tmpDirectory is
            // actually gone).
            TryDeleteDirectory(tmpDirectory);

            if (isVariantJob)
            {
                _library.CompleteVariantJob(job.Id, job.MediaId, finalPath);
            }
            else
            {
                _library.CompleteMasterJob(job.Id, job.MediaId, finalPath, probeResult.HasAudio, probeResult.DurationSeconds);
                await GenerateVideoThumbnailAsync(job.MediaId, finalPath, jobCts.Token);
            }
        }
        catch (OperationCanceledException) when (jobCts.IsCancellationRequested)
        {
            // Preempted by an output opening (or app shutdown) - not a real failure: delete the
            // partial temp output and put the job back exactly where it was (queued, attempts
            // unchanged), same as MediaLibrary.ResetRunningJobsToQueued's crash-recovery outcome.
            RequeueAndCleanUp(job, tmpDirectory);
        }
        catch (Exception ex)
        {
            FailAndCleanUp(job, tmpDirectory, ex.Message);
        }
        finally
        {
            lock (_lock)
            {
                if (ReferenceEquals(_currentJobCts, jobCts))
                {
                    _currentJobCts = null;
                }
            }

            jobCts.Dispose();
        }
    }

    // Best-effort (design section 6): a thumbnail failure never affects the medium's
    // already-recorded "ready" status from CompleteMasterJob above, so every failure path here is
    // swallowed rather than surfaced through FailJob, and there is no retry.
    private async Task GenerateVideoThumbnailAsync(Guid mediaId, string masterPath, CancellationToken cancellationToken)
    {
        try
        {
            var thumbnailDirectory = Path.Combine(_mediaRootDirectory, "thumbnails");
            Directory.CreateDirectory(thumbnailDirectory);
            var thumbnailPath = Path.Combine(thumbnailDirectory, $"{mediaId}.jpg");
            var arguments = BuildThumbnailArguments(masterPath, thumbnailPath);
            var result = await ProcessRunner.RunAsync(_ffmpegExecutablePath, arguments, ThumbnailTimeout, cancellationToken);

            if (result.ExitCode == 0 && File.Exists(thumbnailPath))
            {
                _library.SetThumbnail(mediaId, thumbnailPath);
            }
        }
        catch (Exception)
        {
            // E.g. a video too short to have a frame at second 1, cancellation because an output
            // opened, or a timeout - none of these should ever surface as a job failure.
        }
    }

    private void GenerateImageThumbnail(Guid mediaId, string imagePath)
    {
        try
        {
            var thumbnailDirectory = Path.Combine(_mediaRootDirectory, "thumbnails");
            Directory.CreateDirectory(thumbnailDirectory);
            var thumbnailPath = Path.Combine(thumbnailDirectory, $"{mediaId}.jpg");

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 320;
            bitmap.UriSource = new Uri(imagePath);
            bitmap.EndInit();
            bitmap.Freeze();

            var encoder = new JpegBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(thumbnailPath))
            {
                encoder.Save(stream);
            }

            _library.SetThumbnail(mediaId, thumbnailPath);
        }
        catch (Exception)
        {
            // Same rationale as GenerateVideoThumbnailAsync above.
        }
    }

    // Design section 6: single-frame extraction at second 1, scaled to a 320px-wide thumbnail.
    internal static IReadOnlyList<string> BuildThumbnailArguments(string inputPath, string outputPath) =>
    [
        "-y",
        "-i", inputPath,
        "-ss", "1",
        "-frames:v", "1",
        "-vf", "scale=320:-1",
        outputPath,
    ];

    private void FailAndCleanUp(MediaJobRecord job, string tmpDirectory, string errorMessage)
    {
        // Clean up before recording the terminal state (same order as RequeueAndCleanUp below):
        // a test (or any other observer) polling on "has state become 'failed' yet?" must never
        // be able to see the DB flip before tmpDirectory is actually gone - these two steps are
        // not atomic, and FailJob running first leaves an observable window where the job reads
        // as terminally failed while its tmp directory still exists on disk.
        TryDeleteDirectory(tmpDirectory);
        _library.FailJob(job.Id, job.MediaId, job.Kind, errorMessage);
    }

    private void RequeueAndCleanUp(MediaJobRecord job, string tmpDirectory)
    {
        TryDeleteDirectory(tmpDirectory);
        _library.RequeueInterruptedJob(job.Id, job.MediaId, job.Kind);
    }

    // Design section 8, "FFmpeg — normalización a máster". ArgumentList (via ProcessRunner)
    // always - never a shell-interpolated string.
    internal static IReadOnlyList<string> BuildMasterArguments(string inputPath, string outputPath) =>
    [
        "-y",
        "-i", inputPath,
        "-map", "0:v:0",
        "-map", "0:a:0?",
        "-vf", "scale=w=min(iw\\,1920):h=min(ih\\,1080):force_original_aspect_ratio=decrease",
        "-r", "30",
        "-c:v", "h264_mf",
        "-b:v", "6M",
        "-pix_fmt", "yuv420p",
        "-c:a", "aac",
        "-ar", "48000",
        "-ac", "2",
        "-movflags", "+faststart",
        outputPath,
    ];

    // Design section 8, "FFmpeg — variante 720p" (post-3A spec correction adds -b:v 3M; without
    // it h264_mf falls back to a very low default bitrate, same issue BuildMasterArguments' own
    // -b:v 6M fixes for the master). Input is always media.MasterPath, never
    // tmp\{mediaId}\original.mp4 - a variant job's medium has already been normalized once and
    // has no staged original left to read.
    internal static IReadOnlyList<string> BuildVariantArguments(string masterPath, string outputPath) =>
    [
        "-y",
        "-i", masterPath,
        "-vf", "scale=1280:720:force_original_aspect_ratio=decrease",
        "-r", "30",
        "-c:v", "h264_mf",
        "-b:v", "3M",
        "-pix_fmt", "yuv420p",
        "-c:a", "aac",
        "-ar", "48000",
        "-ac", "2",
        "-movflags", "+faststart",
        outputPath,
    ];

    // Same rationale/pattern as MediaImporter.TryDeleteDirectory: clears ReadOnly attributes
    // before deleting (defensive; FFmpeg output isn't expected to be ReadOnly, but this mirrors
    // the established local pattern) and swallows IO/UnauthorizedAccess failures so best-effort
    // cleanup never masks the real outcome already recorded via FailJob/CompleteMasterJob/
    // RequeueInterruptedJob.
    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return;
            }

            foreach (var filePath in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                var attributes = File.GetAttributes(filePath);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(filePath, attributes & ~FileAttributes.ReadOnly);
                }
            }

            Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup only.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup only.
        }
    }
}
