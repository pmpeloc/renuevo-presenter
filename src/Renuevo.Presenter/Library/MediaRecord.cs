namespace Renuevo.Presenter.Library;

public sealed record MediaRecord(
    Guid Id, string OriginalPath, string? MasterPath, string? Variant720pPath,
    bool HasAudio, double? DurationSeconds, string Status, string? ErrorMessage,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? DeletedAt,
    string? ThumbnailPath = null);
