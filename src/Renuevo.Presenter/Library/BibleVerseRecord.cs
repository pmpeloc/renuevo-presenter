namespace Renuevo.Presenter.Library;

public sealed record BibleVerseRecord(Guid VersionId, string Book, int BookOrder, int Chapter, int Verse, string Text);
