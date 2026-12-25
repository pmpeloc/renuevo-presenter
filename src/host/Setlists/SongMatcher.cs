using System.Text.RegularExpressions;
using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Setlists;

/// <summary>Encuentra en la biblioteca una canción que en Renuevo Music puede llamarse distinto.</summary>
public static partial class SongMatcher
{
    // Medido con la biblioteca real (600 canciones): la misma canción escrita por dos personas da 0,84 o
    // más; dos canciones distintas, casi siempre menos de 0,3; los enganchados quedan en el medio.
    private const double SameSong = 0.8;
    private const int MinPairs = 8; // con menos letra, un parecido no dice nada

    public static SongRecord? Find(IReadOnlyList<SongRecord> library, SetlistSong song)
    {
        if (library.FirstOrDefault(s => s.Id == song.Id) is { } sameId)
        {
            return sameId;
        }
        var pairs = Pairs(song.Lyrics);
        var title = Title(song.Title);
        // hay títulos repetidos en la biblioteca: gana el de la letra más parecida
        if (title != "" && library.Where(s => Title(s.Title) == title)
            .MaxBy(s => Similarity(pairs, Pairs(s.Lyrics))) is { } sameTitle)
        {
            return sameTitle;
        }
        if (pairs.Count < MinPairs)
        {
            return null;
        }
        var alike = library.Select(s => (Song: s, Pairs: Pairs(s.Lyrics)))
            .Where(c => c.Pairs.Count >= MinPairs && Similarity(pairs, c.Pairs) >= SameSong)
            .OrderByDescending(c => Similarity(pairs, c.Pairs))
            .ToList();
        // varias candidatas valen solo si son copias de la misma canción
        return alike.Count > 0 && alike.All(c => Similarity(alike[0].Pairs, c.Pairs) >= SameSong) ? alike[0].Song : null;
    }

    private static string Title(string title) => string.Join(' ', Words(title));

    private static IEnumerable<string> Words(string text) =>
        Word().Matches(SongStore.Normalize(SongStore.StripMarkup(text))).Select(m => m.Value);

    // Pares de palabras seguidas, sin repetir: no importa cuántas veces está el coro ni cómo se cortó.
    private static HashSet<(string, string)> Pairs(string lyrics)
    {
        var words = Words(lyrics).ToList();
        return [.. words.Zip(words.Skip(1))];
    }

    private static double Similarity(HashSet<(string, string)> a, HashSet<(string, string)> b) =>
        a.Count + b.Count == 0 ? 0 : 2.0 * a.Count(b.Contains) / (a.Count + b.Count);

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
