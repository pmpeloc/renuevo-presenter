using System.IO;
using Renuevo.Presenter.Library;

namespace Renuevo.Presenter.Import.FreeShow;

public static class FreeShowFileImport
{
    public static IReadOnlyList<SongDraft> Parse(string fileExtension, Stream stream)
    {
        if (string.Equals(fileExtension, ".show", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = new StreamReader(stream);
            return [FreeShowShowParser.Parse(reader.ReadToEnd())];
        }

        return FreeShowProjectParser.Parse(stream);
    }

    public static IReadOnlyList<FreeShowPreviewRow> BuildRows(IReadOnlyList<FreeShowImportResult> evaluated) =>
        evaluated.Select(result => result switch
        {
            PossibleDuplicateSong duplicate => new FreeShowPreviewRow(duplicate.Draft, isDuplicate: true, duplicate.Existing.Title),
            _ => new FreeShowPreviewRow(result.Draft, isDuplicate: false, duplicateOfTitle: null),
        }).ToList();
}

public sealed class FreeShowPreviewRow
{
    public FreeShowPreviewRow(SongDraft draft, bool isDuplicate, string? duplicateOfTitle)
    {
        Draft = draft;
        IsDuplicate = isDuplicate;
        DuplicateOfTitle = duplicateOfTitle;
        IsSelected = !isDuplicate;
    }

    public SongDraft Draft { get; }
    public bool IsDuplicate { get; }
    public string? DuplicateOfTitle { get; }
    public bool IsSelected { get; set; }
    public string StatusLabel => IsDuplicate ? $"Ya existe: {DuplicateOfTitle}" : "Nueva";
}
