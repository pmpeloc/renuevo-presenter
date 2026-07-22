namespace Renuevo.Presenter.Library;

public sealed class ConcurrencyException : Exception
{
    public ConcurrencyException(Guid id)
        : base($"La canción {id} no coincide con la revisión esperada; fue modificada o eliminada por otro proceso.")
    {
        Id = id;
    }

    public Guid Id { get; }
}
