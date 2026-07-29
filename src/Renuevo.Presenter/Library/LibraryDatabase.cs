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

        CREATE TABLE IF NOT EXISTS media (
            id TEXT PRIMARY KEY,
            original_path TEXT NOT NULL,
            master_path TEXT NULL,
            variant_720p_path TEXT NULL,
            has_audio INTEGER NOT NULL DEFAULT 0,
            duration_seconds REAL NULL,
            status TEXT NOT NULL DEFAULT 'pending',
            error_message TEXT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            deleted_at TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS ffmpeg_jobs (
            id TEXT PRIMARY KEY,
            media_id TEXT NOT NULL REFERENCES media(id),
            kind TEXT NOT NULL,
            state TEXT NOT NULL DEFAULT 'queued',
            attempts INTEGER NOT NULL DEFAULT 0,
            error_message TEXT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_ffmpeg_jobs_state ON ffmpeg_jobs(state);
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

        EnsureColumn(Connection, "songs", "category", "category TEXT NULL");
        EnsureColumn(Connection, "media", "thumbnail_path", "thumbnail_path TEXT NULL");
    }

    // Adds a column to an already-created table (CREATE TABLE IF NOT EXISTS above only handles
    // brand-new tables). Idempotent: checks pragma_table_info before altering, so reopening an
    // already-migrated database never re-runs the ALTER TABLE.
    private static void EnsureColumn(SqliteConnection connection, string table, string column, string columnDdl)
    {
        using var check = connection.CreateCommand();
        check.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = $column;";
        check.Parameters.AddWithValue("$column", column);
        var exists = (long)check.ExecuteScalar()! > 0;

        if (!exists)
        {
            using var alter = connection.CreateCommand();
            alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {columnDdl};";
            alter.ExecuteNonQuery();
        }
    }

    public SqliteConnection Connection { get; }

    // Microsoft.Data.Sqlite does not guarantee thread-safety for concurrent use of one
    // SqliteConnection/SqliteCommand instance from multiple threads. LibraryDatabase holds
    // exactly one shared SqliteConnection, and MediaNormalizationQueue's background thread calls
    // MediaLibrary concurrently with the UI/test thread calling any of the four library classes
    // over that same connection - every touch of Connection across SongLibrary, PlaylistLibrary,
    // BibleLibrary and MediaLibrary must be serialized under this lock (`lock` on Monitor is
    // reentrant per-thread, so a library method calling another library method on the same
    // thread while already holding this lock is safe).
    public object ConnectionLock { get; } = new();

    public void Dispose() => Connection.Dispose();
}
