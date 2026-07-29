using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

/// <summary>
/// Stress test proving <see cref="LibraryDatabase.Connection"/> survives real concurrent use from
/// multiple threads across all four library classes at once - the same shape of concurrency
/// <see cref="Renuevo.Presenter.Ffmpeg.MediaNormalizationQueue"/>'s background loop exercises
/// against the UI/test thread in production. A race here is inherently probabilistic (see
/// .superpowers/sdd/task-18-report.md, "Flake 2"), so this hammers many workers over many
/// iterations to give a real regression a good chance of surfacing as either a thrown exception
/// (NullReferenceException/ArgumentOutOfRangeException from SqliteConnection's internal
/// bookkeeping were the symptoms observed in the investigation) or as corrupted/lost data.
/// </summary>
public sealed class LibraryDatabaseConcurrencyTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly SongLibrary _songLibrary;
    private readonly PlaylistLibrary _playlistLibrary;
    private readonly BibleLibrary _bibleLibrary;
    private readonly MediaLibrary _mediaLibrary;

    public LibraryDatabaseConcurrencyTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");
        _database = new LibraryDatabase(_path);
        _songLibrary = new SongLibrary(_database);
        _playlistLibrary = new PlaylistLibrary(_database);
        _bibleLibrary = new BibleLibrary(_database);
        _mediaLibrary = new MediaLibrary(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    [Fact]
    public async Task ConcurrentOperationsAcrossAllFourLibrariesCompleteWithoutExceptionsOrCorruption()
    {
        const int WorkerCount = 16;
        const int IterationsPerWorker = 50;

        var playlist = _playlistLibrary.Create("Concurrencia");
        var bibleVersion = _bibleLibrary.Import(
            "Version de prueba",
            "VP",
            [new Renuevo.Presenter.Import.Bibles.BibleVerseDraft("Juan", 43, 3, 16, "Porque de tal manera amó Dios al mundo...")]);

        var expectedSongIds = new System.Collections.Concurrent.ConcurrentBag<Guid>();
        var expectedMediaIds = new System.Collections.Concurrent.ConcurrentBag<Guid>();

        var tasks = new Task[WorkerCount];
        for (var worker = 0; worker < WorkerCount; worker++)
        {
            var workerIndex = worker;
            tasks[worker] = Task.Run(() =>
            {
                for (var i = 0; i < IterationsPerWorker; i++)
                {
                    switch ((workerIndex + i) % 8)
                    {
                        case 0:
                        {
                            var song = _songLibrary.Create(SampleDraft($"Cancion {workerIndex}-{i}"));
                            expectedSongIds.Add(song.Id);
                            break;
                        }
                        case 1:
                            _songLibrary.Search("Cancion");
                            break;
                        case 2:
                        {
                            var item = _playlistLibrary.AddItem(playlist.Id, new PlaylistItemDraft("song", Guid.NewGuid().ToString()));
                            _playlistLibrary.RemoveItem(playlist.Id, item.Id);
                            break;
                        }
                        case 3:
                            _playlistLibrary.List();
                            _playlistLibrary.Find(playlist.Id);
                            break;
                        case 4:
                        {
                            var media = _mediaLibrary.Create($@"C:\videos\{workerIndex}-{i}.mp4");
                            expectedMediaIds.Add(media.Id);
                            var job = _mediaLibrary.EnqueueJob(media.Id, "master");
                            _mediaLibrary.MarkJobRunning(job.Id, media.Id, "master");
                            _mediaLibrary.CompleteMasterJob(job.Id, media.Id, $@"C:\lib\master\{media.Id}.mp4", true, 10.0);
                            break;
                        }
                        case 5:
                            _mediaLibrary.List();
                            _mediaLibrary.NextQueuedJob();
                            break;
                        case 6:
                            _bibleLibrary.ListBooks(bibleVersion.Id);
                            _bibleLibrary.FindVerses(bibleVersion.Id, "Juan", 3);
                            break;
                        default:
                            _bibleLibrary.ListVersions();
                            break;
                    }
                }
            });
        }

        // Task.WhenAll re-throws (as an AggregateException surfaced by Assert-less await) if any
        // worker's SqliteConnection/SqliteCommand call threw - that alone is the primary
        // regression signal for this test.
        await Task.WhenAll(tasks);

        // Data integrity: every write that happened must be readable back and none lost or
        // duplicated, proving the shared connection's command execution wasn't corrupted by the
        // concurrent access, not just that it avoided throwing.
        foreach (var songId in expectedSongIds)
        {
            Assert.NotNull(_songLibrary.Find(songId));
        }

        foreach (var mediaId in expectedMediaIds)
        {
            var media = _mediaLibrary.Find(mediaId);
            Assert.NotNull(media);
            Assert.Equal("ready", media!.Status);
        }

        var allSongs = _songLibrary.Search(null);
        Assert.Equal(expectedSongIds.Count, allSongs.Count);
    }

    private static SongDraft SampleDraft(string title) => new(
        title,
        Author: null,
        Composer: null,
        Publisher: null,
        Copyright: null,
        Ccli: null,
        Year: null,
        Key: null,
        Category: null,
        Sections: [],
        Sequence: []);
}
