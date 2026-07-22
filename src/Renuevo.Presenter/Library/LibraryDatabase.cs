using Microsoft.Data.Sqlite;

namespace Renuevo.Presenter.Library;

public sealed class LibraryDatabase : IDisposable
{
    private const string Ddl = """
        CREATE TABLE IF NOT EXISTS songs (
            id TEXT PRIMARY KEY,
            title TEXT NOT NULL,
            search_text TEXT NOT NULL,
            payload TEXT NOT NULL,
            revision INTEGER NOT NULL DEFAULT 1,
            updated_by TEXT NOT NULL DEFAULT 'local-operator',
            updated_at TEXT NOT NULL,
            deleted_at TEXT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_songs_search_text ON songs(search_text);

        CREATE TABLE IF NOT EXISTS playlists (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            deleted_at TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS playlist_items (
            id TEXT PRIMARY KEY,
            playlist_id TEXT NOT NULL REFERENCES playlists(id),
            position INTEGER NOT NULL,
            item_type TEXT NOT NULL,
            item_ref TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_playlist_items_playlist ON playlist_items(playlist_id, position);

        CREATE TABLE IF NOT EXISTS bible_versions (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            abbreviation TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS bible_verses (
            version_id TEXT NOT NULL REFERENCES bible_versions(id),
            book TEXT NOT NULL,
            book_order INTEGER NOT NULL,
            chapter INTEGER NOT NULL,
            verse INTEGER NOT NULL,
            text TEXT NOT NULL,
            PRIMARY KEY (version_id, book, chapter, verse)
        );
        """;

    public LibraryDatabase(string path)
    {
        Connection = new SqliteConnection($"Data Source={path}");
        Connection.Open();

        using (var pragma = Connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL;";
            pragma.ExecuteNonQuery();
        }

        using (var schema = Connection.CreateCommand())
        {
            schema.CommandText = Ddl;
            schema.ExecuteNonQuery();
        }
    }

    public SqliteConnection Connection { get; }

    public void Dispose() => Connection.Dispose();
}
