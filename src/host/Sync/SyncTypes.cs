namespace RenuevoPresenter.Host.Sync;

public sealed record RemoteSong(string Id, string Title, string Lyrics, string UpdatedAt, string? DeletedAt);

public sealed record RemoteMedia(
    string Id, string Hash, string Kind, string OriginalName, string? File, string UpdatedAt, string? DeletedAt);

public sealed record RemoteBibleVersion(string Code, string Name, string StoragePath);

public sealed record SyncStatus(
    bool Offline, string? LastSync, int Pending, int Conflicts,
    long StorageBytes, long StorageLimitBytes, bool ServerMissing = false);

public sealed record SongConflict(
    string Id, string LocalTitle, string LocalLyrics, string RemoteTitle, string RemoteLyrics,
    string RemoteUpdatedAt, string? RemoteDeletedAt);

/// <summary>Lo que el motor de sync necesita del mundo exterior (Supabase en producción).</summary>
public interface ISyncTransport
{
    /// <summary>Hay internet pero el host del proyecto no existe en DNS: Supabase lo pausó.</summary>
    Task<bool> IsServerMissingAsync();

    Task<IReadOnlyList<RemoteSong>> GetSongsSinceAsync(string? sinceIso);
    Task<RemoteSong?> GetSongAsync(string id);
    /// <summary>Upsert condicionado a que el remoto siga en baseUpdatedAt. Devuelve el
    /// updated_at remoto resultante, o null si la base no coincide (conflicto).</summary>
    Task<string?> UpsertSongAsync(RemoteSong song, string? baseUpdatedAt);
    /// <summary>Upsert incondicional (crear, o resolución "quedarme con la mía").</summary>
    Task<string> ForceUpsertSongAsync(RemoteSong song);

    Task<IReadOnlyList<RemoteMedia>> GetMediaSinceAsync(string? sinceIso);
    Task<string> ForceUpsertMediaAsync(RemoteMedia media);
    Task UploadFileAsync(string bucket, string path, string localFile);
    Task DownloadFileAsync(string bucket, string path, string localFile);

    /// <summary>Bytes totales usados en Storage (buckets media + bibles).</summary>
    Task<long> GetStorageBytesAsync();

    Task<IReadOnlyList<RemoteBibleVersion>> GetBibleVersionsAsync();
    Task UpsertBibleVersionAsync(RemoteBibleVersion version);

    Task<string?> GetSettingAsync(string key);
    Task SetSettingAsync(string key, string json);
}
