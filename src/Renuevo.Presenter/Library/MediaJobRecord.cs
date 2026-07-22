namespace Renuevo.Presenter.Library;

public sealed record MediaJobRecord(
    Guid Id, Guid MediaId, string Kind, string State, int Attempts,
    string? ErrorMessage, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
