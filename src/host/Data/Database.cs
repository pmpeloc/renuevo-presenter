using Microsoft.Data.Sqlite;

namespace RenuevoPresenter.Host.Data;

public sealed class Database : IDisposable
{
    private readonly SqliteConnection _connection;

    public Database(string path)
    {
        _connection = new SqliteConnection($"Data Source={path}");
        _connection.Open();
        Execute("PRAGMA journal_mode=WAL");
        Execute(
            """
            CREATE TABLE IF NOT EXISTS songs (
                id TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                lyrics TEXT NOT NULL,
                title_norm TEXT NOT NULL,
                lyrics_norm TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                deleted_at TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS service_items (
                id TEXT PRIMARY KEY,
                kind TEXT NOT NULL,
                ref_id TEXT NULL,
                title TEXT NOT NULL,
                position INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS media (
                id TEXT PRIMARY KEY,
                hash TEXT NOT NULL UNIQUE,
                kind TEXT NOT NULL,
                original_name TEXT NOT NULL,
                file TEXT NULL,
                status TEXT NOT NULL,
                error TEXT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS bible_versions (
                code TEXT PRIMARY KEY,
                name TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS bible_verses (
                version TEXT NOT NULL,
                book INTEGER NOT NULL,
                chapter INTEGER NOT NULL,
                verse INTEGER NOT NULL,
                text TEXT NOT NULL,
                text_norm TEXT NOT NULL,
                PRIMARY KEY (version, book, chapter, verse)
            );
            CREATE TABLE IF NOT EXISTS sync_state (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS sync_conflicts (
                id TEXT PRIMARY KEY,
                local_title TEXT NOT NULL,
                local_lyrics TEXT NOT NULL,
                remote_title TEXT NOT NULL,
                remote_lyrics TEXT NOT NULL,
                remote_updated_at TEXT NOT NULL,
                remote_deleted_at TEXT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS media_folders (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                position INTEGER NOT NULL,
                updated_at TEXT NOT NULL,
                deleted INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS media_folder_items (
                hash TEXT PRIMARY KEY,
                folder_id TEXT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS media_tags (
                hash TEXT PRIMARY KEY,
                tags TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS media_use_days (
                hash TEXT NOT NULL,
                day TEXT NOT NULL,
                PRIMARY KEY (hash, day)
            );
            CREATE TABLE IF NOT EXISTS song_backgrounds (
                song_id TEXT PRIMARY KEY,
                hash TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS deliveries (
                id TEXT PRIMARY KEY,
                version INTEGER NOT NULL,
                date TEXT NOT NULL,
                kind TEXT NOT NULL,
                title TEXT NOT NULL,
                state TEXT NOT NULL,
                ref_kind TEXT NULL,
                ref_id TEXT NULL,
                service_item_id TEXT NULL,
                placed_version INTEGER NOT NULL DEFAULT 0,
                slides INTEGER NULL,
                message TEXT NOT NULL DEFAULT '',
                receipt_sent INTEGER NOT NULL DEFAULT 0,
                stale TEXT NOT NULL DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS setlist_songs (
                list_id TEXT NOT NULL,
                date TEXT NOT NULL,
                song_id TEXT NOT NULL,
                ref_id TEXT NOT NULL,
                item_id TEXT NULL,
                PRIMARY KEY (list_id, date, song_id)
            );
            """);
        // dirty=1 por defecto: lo ya existente (catálogo importado antes de la
        // sync) se considera pendiente de subir en la primera sincronización.
        EnsureColumn("songs", "dirty", "dirty INTEGER NOT NULL DEFAULT 1");
        EnsureColumn("songs", "remote_updated_at", "remote_updated_at TEXT NULL");
        EnsureColumn("media", "dirty", "dirty INTEGER NOT NULL DEFAULT 1");
        EnsureColumn("media", "local_only", "local_only INTEGER NOT NULL DEFAULT 0");
        // eliminado solo en esta compu: la fila queda como lápida para que la sync no lo vuelva a bajar
        EnsureColumn("media", "removed", "removed INTEGER NOT NULL DEFAULT 0");
        // uses: lo que contó la 0.1.54/55 (toques sueltos); pasa una vez a media_use_days, que cuenta reuniones
        EnsureColumn("media", "uses", "uses INTEGER NOT NULL DEFAULT 0");
        EnsureColumn("media", "created_at", "created_at TEXT NULL");
        Execute("UPDATE media SET created_at = updated_at WHERE created_at IS NULL"); // lo que ya estaba
        Execute("""
            INSERT OR IGNORE INTO media_use_days (hash, day)
                SELECT substr(hash, 1, 12), date('now', 'localtime') FROM media WHERE uses > 0;
            UPDATE media SET uses = 0 WHERE uses > 0;
            """);
    }

    private void EnsureColumn(string table, string column, string ddl)
    {
        using var command = Command($"PRAGMA table_info({table})");
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }
        Execute($"ALTER TABLE {table} ADD COLUMN {ddl}");
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "library.db");

    public SqliteCommand Command(string sql)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        return command;
    }

    public void Execute(string sql)
    {
        using var command = Command(sql);
        command.ExecuteNonQuery();
    }

    // SQLite serializa escrituras; un lock simple evita colisiones entre el
    // operador y el editor LAN sin transacciones anidadas.
    public Lock WriteLock { get; } = new();

    public void Dispose()
    {
        _connection.Dispose();
        SqliteConnection.ClearPool(_connection);
    }
}
