using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

public sealed class LibraryDatabaseTests
{
    [Fact]
    public void CreatesSchemaOnFirstOpen()
    {
        var path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");

        try
        {
            using var database = new LibraryDatabase(path);

            using var command = database.Connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name;";
            using var reader = command.ExecuteReader();

            var tables = new List<string>();
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }

            Assert.Equal(
                new[] { "bible_verses", "bible_versions", "ffmpeg_jobs", "media", "playlist_items", "playlists", "songs" },
                tables);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
