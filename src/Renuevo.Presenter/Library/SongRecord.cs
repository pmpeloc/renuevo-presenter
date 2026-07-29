namespace Renuevo.Presenter.Library;

public sealed record SongRecord(
    Guid Id,
    string Title,
    string? Author,
    string? Composer,
    string? Publisher,
    string? Copyright,
    string? Ccli,
    int? Year,
    string? Key,
    string? Category,
    IReadOnlyList<SongSection> Sections,
    IReadOnlyList<string> Sequence,
    int Revision,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt);
