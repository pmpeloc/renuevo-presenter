using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Renuevo.Presenter.Library;

public sealed class MediaLibrary
{
    private readonly LibraryDatabase _database;

    public MediaLibrary(LibraryDatabase database)
    {
        _database = database;
    }

    public MediaRecord Create(string originalPath)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                INSERT INTO media (id, original_path, status, created_at, updated_at)
                VALUES ($id, $originalPath, 'pending', $createdAt, $updatedAt);
                """;
            command.Parameters.AddWithValue("$id", id.ToString());
            command.Parameters.AddWithValue("$originalPath", originalPath);
            command.Parameters.AddWithValue("$createdAt", now.ToString("o"));
            command.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            command.ExecuteNonQuery();
        }

        return new MediaRecord(id, originalPath, null, null, false, null, "pending", null, now, now, null);
    }

    // Best-effort: called after a master job completes, for both video (ffmpeg frame extraction)
    // and image (BitmapImage resize) thumbnails. A failure to generate one must never affect the
    // medium's already-recorded "ready" status, so this is a separate write from
    // CompleteMasterJob rather than an extra parameter on it.
    public void SetThumbnail(Guid mediaId, string thumbnailPath)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = "UPDATE media SET thumbnail_path = $thumbnailPath, updated_at = $updatedAt WHERE id = $id;";
            command.Parameters.AddWithValue("$thumbnailPath", thumbnailPath);
            command.Parameters.AddWithValue("$updatedAt", DateTimeOffset.UtcNow.ToString("o"));
            command.Parameters.AddWithValue("$id", mediaId.ToString());
            command.ExecuteNonQuery();
        }
    }

    public MediaJobRecord EnqueueJob(Guid mediaId, string kind)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                INSERT INTO ffmpeg_jobs (id, media_id, kind, state, attempts, created_at, updated_at)
                VALUES ($id, $mediaId, $kind, 'queued', 0, $createdAt, $updatedAt);
                """;
            command.Parameters.AddWithValue("$id", id.ToString());
            command.Parameters.AddWithValue("$mediaId", mediaId.ToString());
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$createdAt", now.ToString("o"));
            command.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            command.ExecuteNonQuery();
        }

        return new MediaJobRecord(id, mediaId, kind, "queued", 0, null, now, now);
    }

    public MediaJobRecord? NextQueuedJob()
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                SELECT id, media_id, kind, state, attempts, error_message, created_at, updated_at
                FROM ffmpeg_jobs
                WHERE state = 'queued'
                ORDER BY created_at ASC
                LIMIT 1;
                """;

            using var reader = command.ExecuteReader();
            return reader.Read() ? ReadJob(reader) : null;
        }
    }

    public void MarkJobRunning(Guid jobId, Guid mediaId, string kind)
    {
        var now = DateTimeOffset.UtcNow;

        lock (_database.ConnectionLock)
        {
            using var updateJob = _database.Connection.CreateCommand();
            updateJob.CommandText = "UPDATE ffmpeg_jobs SET state = 'running', updated_at = $updatedAt WHERE id = $id;";
            updateJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateJob.Parameters.AddWithValue("$id", jobId.ToString());
            updateJob.ExecuteNonQuery();

            if (kind == "master")
            {
                using var updateMedia = _database.Connection.CreateCommand();
                updateMedia.CommandText = "UPDATE media SET status = 'processing', updated_at = $updatedAt WHERE id = $id;";
                updateMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
                updateMedia.Parameters.AddWithValue("$id", mediaId.ToString());
                updateMedia.ExecuteNonQuery();
            }
        }
    }

    public void CompleteMasterJob(Guid jobId, Guid mediaId, string masterPath, bool hasAudio, double durationSeconds)
    {
        var now = DateTimeOffset.UtcNow;

        lock (_database.ConnectionLock)
        {
            using var updateJob = _database.Connection.CreateCommand();
            updateJob.CommandText = "UPDATE ffmpeg_jobs SET state = 'done', updated_at = $updatedAt WHERE id = $id;";
            updateJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateJob.Parameters.AddWithValue("$id", jobId.ToString());
            updateJob.ExecuteNonQuery();

            using var updateMedia = _database.Connection.CreateCommand();
            updateMedia.CommandText = """
                UPDATE media
                SET master_path = $masterPath, has_audio = $hasAudio, duration_seconds = $durationSeconds,
                    status = 'ready', updated_at = $updatedAt
                WHERE id = $id;
                """;
            updateMedia.Parameters.AddWithValue("$masterPath", masterPath);
            updateMedia.Parameters.AddWithValue("$hasAudio", hasAudio ? 1 : 0);
            updateMedia.Parameters.AddWithValue("$durationSeconds", durationSeconds);
            updateMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateMedia.Parameters.AddWithValue("$id", mediaId.ToString());
            updateMedia.ExecuteNonQuery();
        }
    }

    public MediaJobRecord EnqueueVariantJob(Guid mediaId)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        lock (_database.ConnectionLock)
        {
            using var insertJob = _database.Connection.CreateCommand();
            insertJob.CommandText = """
                INSERT INTO ffmpeg_jobs (id, media_id, kind, state, attempts, created_at, updated_at)
                VALUES ($id, $mediaId, 'variant_720p', 'queued', 0, $createdAt, $updatedAt);
                """;
            insertJob.Parameters.AddWithValue("$id", id.ToString());
            insertJob.Parameters.AddWithValue("$mediaId", mediaId.ToString());
            insertJob.Parameters.AddWithValue("$createdAt", now.ToString("o"));
            insertJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            insertJob.ExecuteNonQuery();

            using var updateMedia = _database.Connection.CreateCommand();
            updateMedia.CommandText = "UPDATE media SET status = 'optimizing', updated_at = $updatedAt WHERE id = $id;";
            updateMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateMedia.Parameters.AddWithValue("$id", mediaId.ToString());
            updateMedia.ExecuteNonQuery();
        }

        return new MediaJobRecord(id, mediaId, "variant_720p", "queued", 0, null, now, now);
    }

    public void CompleteVariantJob(Guid jobId, Guid mediaId, string variant720pPath)
    {
        var now = DateTimeOffset.UtcNow;

        lock (_database.ConnectionLock)
        {
            using var updateJob = _database.Connection.CreateCommand();
            updateJob.CommandText = "UPDATE ffmpeg_jobs SET state = 'done', updated_at = $updatedAt WHERE id = $id;";
            updateJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateJob.Parameters.AddWithValue("$id", jobId.ToString());
            updateJob.ExecuteNonQuery();

            using var updateMedia = _database.Connection.CreateCommand();
            updateMedia.CommandText = """
                UPDATE media
                SET variant_720p_path = $variant720pPath, status = 'ready', error_message = NULL, updated_at = $updatedAt
                WHERE id = $id;
                """;
            updateMedia.Parameters.AddWithValue("$variant720pPath", variant720pPath);
            updateMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateMedia.Parameters.AddWithValue("$id", mediaId.ToString());
            updateMedia.ExecuteNonQuery();
        }
    }

    public void FailJob(Guid jobId, Guid mediaId, string kind, string errorMessage)
    {
        var now = DateTimeOffset.UtcNow;
        var mediaStatus = kind == "master" ? "failed" : "ready";

        lock (_database.ConnectionLock)
        {
            using var updateJob = _database.Connection.CreateCommand();
            updateJob.CommandText = """
                UPDATE ffmpeg_jobs SET state = 'failed', error_message = $errorMessage, updated_at = $updatedAt
                WHERE id = $id;
                """;
            updateJob.Parameters.AddWithValue("$errorMessage", errorMessage);
            updateJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateJob.Parameters.AddWithValue("$id", jobId.ToString());
            updateJob.ExecuteNonQuery();

            using var updateMedia = _database.Connection.CreateCommand();
            updateMedia.CommandText = """
                UPDATE media SET status = $status, error_message = $errorMessage, updated_at = $updatedAt
                WHERE id = $id;
                """;
            updateMedia.Parameters.AddWithValue("$status", mediaStatus);
            updateMedia.Parameters.AddWithValue("$errorMessage", errorMessage);
            updateMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateMedia.Parameters.AddWithValue("$id", mediaId.ToString());
            updateMedia.ExecuteNonQuery();
        }
    }

    public void RequeueInterruptedJob(Guid jobId, Guid mediaId, string kind)
    {
        var now = DateTimeOffset.UtcNow;
        var mediaStatus = kind == "master" ? "pending" : "ready";

        lock (_database.ConnectionLock)
        {
            using var updateJob = _database.Connection.CreateCommand();
            updateJob.CommandText = "UPDATE ffmpeg_jobs SET state = 'queued', updated_at = $updatedAt WHERE id = $id;";
            updateJob.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateJob.Parameters.AddWithValue("$id", jobId.ToString());
            updateJob.ExecuteNonQuery();

            using var updateMedia = _database.Connection.CreateCommand();
            updateMedia.CommandText = "UPDATE media SET status = $status, updated_at = $updatedAt WHERE id = $id;";
            updateMedia.Parameters.AddWithValue("$status", mediaStatus);
            updateMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateMedia.Parameters.AddWithValue("$id", mediaId.ToString());
            updateMedia.ExecuteNonQuery();
        }
    }

    public MediaRecord? Find(Guid id)
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                SELECT id, original_path, master_path, variant_720p_path, has_audio, duration_seconds,
                       status, error_message, created_at, updated_at, deleted_at, thumbnail_path
                FROM media
                WHERE id = $id;
                """;
            command.Parameters.AddWithValue("$id", id.ToString());

            using var reader = command.ExecuteReader();
            return reader.Read() ? ReadMedia(reader) : null;
        }
    }

    private static MediaRecord ReadMedia(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(0)),
        reader.GetString(1),
        reader.IsDBNull(2) ? null : reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetString(3),
        reader.GetInt64(4) != 0,
        reader.IsDBNull(5) ? null : reader.GetDouble(5),
        reader.GetString(6),
        reader.IsDBNull(7) ? null : reader.GetString(7),
        ParseTimestamp(reader.GetString(8)),
        ParseTimestamp(reader.GetString(9)),
        reader.IsDBNull(10) ? null : ParseTimestamp(reader.GetString(10)),
        reader.IsDBNull(11) ? null : reader.GetString(11));

    public IReadOnlyList<MediaRecord> List()
    {
        lock (_database.ConnectionLock)
        {
            using var command = _database.Connection.CreateCommand();
            command.CommandText = """
                SELECT id, original_path, master_path, variant_720p_path, has_audio, duration_seconds,
                       status, error_message, created_at, updated_at, deleted_at, thumbnail_path
                FROM media
                WHERE deleted_at IS NULL
                ORDER BY created_at ASC;
                """;

            using var reader = command.ExecuteReader();
            var results = new List<MediaRecord>();
            while (reader.Read())
            {
                results.Add(ReadMedia(reader));
            }

            return results;
        }
    }

    public void ResetRunningJobsToQueued()
    {
        var now = DateTimeOffset.UtcNow;

        lock (_database.ConnectionLock)
        {
            using var updateJobs = _database.Connection.CreateCommand();
            updateJobs.CommandText = "UPDATE ffmpeg_jobs SET state = 'queued', updated_at = $updatedAt WHERE state = 'running';";
            updateJobs.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateJobs.ExecuteNonQuery();

            using var updateMedia = _database.Connection.CreateCommand();
            updateMedia.CommandText = "UPDATE media SET status = 'pending', updated_at = $updatedAt WHERE status = 'processing';";
            updateMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateMedia.ExecuteNonQuery();

            using var updateOptimizingMedia = _database.Connection.CreateCommand();
            updateOptimizingMedia.CommandText = "UPDATE media SET status = 'ready', updated_at = $updatedAt WHERE status = 'optimizing';";
            updateOptimizingMedia.Parameters.AddWithValue("$updatedAt", now.ToString("o"));
            updateOptimizingMedia.ExecuteNonQuery();
        }
    }

    private static MediaJobRecord ReadJob(SqliteDataReader reader) => new(
        Guid.Parse(reader.GetString(0)),
        Guid.Parse(reader.GetString(1)),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetInt32(4),
        reader.IsDBNull(5) ? null : reader.GetString(5),
        ParseTimestamp(reader.GetString(6)),
        ParseTimestamp(reader.GetString(7)));

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
