using System.Diagnostics;
using System.IO;
using System.Windows;
using Renuevo.Presenter.Ffmpeg;
using Renuevo.Presenter.Library;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter;

public partial class App : System.Windows.Application
{
    private readonly Stopwatch _startupStopwatch = new();

    public PresentationSession Session { get; } = new();
    public LibraryDatabase LibraryDatabase { get; private set; } = null!;
    public SongLibrary SongLibrary { get; private set; } = null!;
    public PlaylistLibrary PlaylistLibrary { get; private set; } = null!;
    public BibleLibrary BibleLibrary { get; private set; } = null!;
    public MediaLibrary MediaLibrary { get; private set; } = null!;
    public MediaNormalizationQueue MediaNormalizationQueue { get; private set; } = null!;
    public string MediaRootDirectory { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        _startupStopwatch.Start();
        var libraryDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Renuevo Presenter");
        Directory.CreateDirectory(libraryDirectory);
        LibraryDatabase = new LibraryDatabase(Path.Combine(libraryDirectory, "library.db"));
        SongLibrary = new SongLibrary(LibraryDatabase);
        PlaylistLibrary = new PlaylistLibrary(LibraryDatabase);
        BibleLibrary = new BibleLibrary(LibraryDatabase);
        MediaLibrary = new MediaLibrary(LibraryDatabase);
        MediaLibrary.ResetRunningJobsToQueued();
        var mediaRootDirectory = Path.Combine(libraryDirectory, "media");
        MediaRootDirectory = mediaRootDirectory;
        var mediaTmpDirectory = Path.Combine(mediaRootDirectory, "tmp");
        TryDeleteDirectory(mediaTmpDirectory);
        MediaNormalizationQueue = new MediaNormalizationQueue(
            MediaLibrary,
            mediaRootDirectory,
            FfmpegTools.FfmpegPath,
            FfmpegTools.FfprobePath);
        base.OnStartup(e);
        Session.Load(new PresentationItemSnapshot(
            Guid.NewGuid(),
            1,
            [
                new("v1-1", "Santo, santo, santo"),
                new("v1-2", "Dios omnipotente"),
                new("c-1", "Tu gloria llena este lugar")
            ]));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        MediaNormalizationQueue?.Dispose();
        LibraryDatabase?.Dispose();
        base.OnExit(e);
    }

    internal TimeSpan CompleteStartupMeasurement()
    {
        _startupStopwatch.Stop();
        return _startupStopwatch.Elapsed;
    }

    // Same rationale/pattern as MediaImporter.TryDeleteDirectory and
    // MediaNormalizationQueue.TryDeleteDirectory: File.Copy preserves the source file's
    // attributes onto the copy, so a ReadOnly operator file (routine on Windows for files from
    // USB drives, DVDs, network shares, or extracted archives) yields a ReadOnly staged copy
    // under media\tmp\. Unlike those two call sites (scoped to a single job), this one runs
    // unconditionally on every app startup, so a raw Directory.Delete throwing
    // UnauthorizedAccessException on a leftover ReadOnly file (e.g. left behind by a crash mid-
    // import) would crash the app before base.OnStartup(e) even runs, and repeat on every launch
    // until an operator manually cleared media\tmp\ outside the app. Clear ReadOnly on every file
    // first, then swallow IO/UnauthorizedAccess failures so best-effort cleanup can never block
    // startup, even if a file is genuinely locked by another process.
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
            // Best-effort cleanup only: startup must proceed regardless.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup only: startup must proceed regardless.
        }
    }
}
