using System.IO;
using Renuevo.Presenter.Library;

namespace Renuevo.Presenter.Ffmpeg;

/// <summary>
/// Copies an operator-selected media file into the library's working area, probes it with
/// ffprobe, and — only if it is valid — registers it in <see cref="MediaLibrary"/> and enqueues
/// the "master" FFmpeg job. The operator's original file at <c>sourcePath</c> is only ever
/// opened for reading (via <see cref="File.Copy(string, string)"/>); it is never written to,
/// moved, or deleted.
/// </summary>
public static class MediaImporter
{
    // 2 GB limit on the operator-supplied source file. Checked via FileInfo.Length BEFORE any
    // copy happens, so an oversized file is rejected without ever being read or copied.
    internal const long MaxSourceSizeBytes = 2L * 1024 * 1024 * 1024;

    public static async Task<MediaRecord> ImportAsync(
        MediaLibrary library,
        string sourcePath,
        string mediaRootDirectory,
        string ffprobeExecutablePath,
        CancellationToken cancellationToken = default)
    {
        var sourceLength = new FileInfo(sourcePath).Length;
        if (sourceLength > MaxSourceSizeBytes)
        {
            throw new InvalidDataException(
                $"El archivo '{sourcePath}' ({sourceLength} bytes) excede el tamaño máximo permitido " +
                $"de {MaxSourceSizeBytes} bytes.");
        }

        // MediaLibrary.Create only assigns the real media id once the probe has already
        // succeeded, so the copy is first staged under a throwaway scratch id.
        var scratchId = Guid.NewGuid();
        var scratchDirectory = Path.Combine(mediaRootDirectory, "tmp", scratchId.ToString());
        Directory.CreateDirectory(scratchDirectory);
        var copyPath = Path.Combine(scratchDirectory, "original.mp4");

        try
        {
            // File.Copy opens sourcePath read-only; sourcePath is never opened again after this.
            File.Copy(sourcePath, copyPath, overwrite: false);

            await MediaProbe.InspectAsync(ffprobeExecutablePath, copyPath, cancellationToken);

            var record = library.Create(sourcePath);
            library.EnqueueJob(record.Id, "master");

            // Success: rename the scratch directory to the real media id and leave the copy in
            // place at {mediaRootDirectory}\tmp\{record.Id}\original.mp4. MediaNormalizationQueue
            // (Task 6) looks up jobs by media id and can pick the copy up directly from there,
            // instead of the source having to be copied a second time.
            var finalDirectory = Path.Combine(mediaRootDirectory, "tmp", record.Id.ToString());
            Directory.Move(scratchDirectory, finalDirectory);

            return record;
        }
        catch
        {
            TryDeleteDirectory(scratchDirectory);
            throw;
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return;
            }

            // File.Copy preserves the source file's attributes onto the copy, so a ReadOnly
            // operator file (routine on Windows for files from USB drives, DVDs, network shares,
            // or extracted archives) yields a ReadOnly staged copy. Directory.Delete throws
            // UnauthorizedAccessException on a ReadOnly file, so clear the attribute on every
            // file under the scratch directory before deleting it.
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
            // Best-effort cleanup: a failed import must surface its original exception, not a
            // secondary one from a locked/already-removed temp directory.
        }
        catch (UnauthorizedAccessException)
        {
            // Same rationale as above: e.g. genuinely locked by another process even after
            // clearing ReadOnly attributes.
        }
    }
}
