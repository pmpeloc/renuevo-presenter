using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Renuevo.Presenter.Library;

namespace Renuevo.Presenter.Import.FreeShow;

public abstract record FreeShowImportResult(SongDraft Draft);

public sealed record NewSong(SongDraft Draft) : FreeShowImportResult(Draft);

public sealed record PossibleDuplicateSong(SongDraft Draft, SongRecord Existing) : FreeShowImportResult(Draft);

public static class FreeShowImportPreview
{
    public static IReadOnlyList<FreeShowImportResult> Evaluate(SongLibrary library, IReadOnlyList<SongDraft> drafts)
    {
        var existing = library.Search(null)
            .Select(summary => library.Find(summary.Id))
            .Where(record => record is not null)
            .Select(record => record!)
            .ToList();

        return drafts.Select(draft => Classify(draft, existing)).ToList();
    }

    private static FreeShowImportResult Classify(SongDraft draft, IReadOnlyList<SongRecord> existing)
    {
        if (!string.IsNullOrWhiteSpace(draft.Ccli))
        {
            var ccliMatch = existing.FirstOrDefault(record =>
                !string.IsNullOrWhiteSpace(record.Ccli) &&
                string.Equals(record.Ccli, draft.Ccli, StringComparison.Ordinal));

            if (ccliMatch is not null)
            {
                return new PossibleDuplicateSong(draft, ccliMatch);
            }
        }

        var normalizedTitle = NormalizeTitle(draft.Title);
        var titleMatch = existing.FirstOrDefault(record => NormalizeTitle(record.Title) == normalizedTitle);

        return titleMatch is not null
            ? new PossibleDuplicateSong(draft, titleMatch)
            : new NewSong(draft);
    }

    private static string NormalizeTitle(string title)
    {
        var decomposed = title.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        var collapsed = Regex.Replace(builder.ToString(), @"\s+", " ").Trim();
        return collapsed.ToLowerInvariant();
    }
}
