namespace Renuevo.Presenter.Library;

public sealed record SongDraft(
    string Title,
    string? Author,
    string? Composer,
    string? Publisher,
    string? Copyright,
    string? Ccli,
    int? Year,
    string? Key,
    IReadOnlyList<SongSection> Sections,
    IReadOnlyList<string> Sequence);
