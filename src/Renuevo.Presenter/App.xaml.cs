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
        var mediaTmpDirectory = Path.Combine(mediaRootDirectory, "tmp");
        if (Directory.Exists(mediaTmpDirectory))
        {
            Directory.Delete(mediaTmpDirectory, recursive: true);
        }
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
}
