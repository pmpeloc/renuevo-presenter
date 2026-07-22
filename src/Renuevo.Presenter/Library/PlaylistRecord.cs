namespace Renuevo.Presenter.Library;

public sealed record PlaylistRecord(Guid Id, string Name, DateTimeOffset UpdatedAt, IReadOnlyList<PlaylistItemRecord> Items);
