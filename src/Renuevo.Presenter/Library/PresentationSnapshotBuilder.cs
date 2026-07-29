using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Renuevo.Presenter.Outputs;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Library;

public static class PresentationSnapshotBuilder
{
    public static PresentationItemSnapshot FromSong(SongRecord song)
    {
        var sectionsByKey = song.Sections.ToDictionary(section => section.Key);
        var slides = new List<SlideSnapshot>();

        foreach (var key in song.Sequence)
        {
            if (sectionsByKey.TryGetValue(key, out var section))
            {
                slides.AddRange(section.Slides);
            }
        }

        return new PresentationItemSnapshot(song.Id, song.Revision, slides);
    }

    public static IReadOnlyList<SlideGridSection> BuildSlideGrid(SongRecord song)
    {
        var sectionsByKey = song.Sections.ToDictionary(section => section.Key);
        var sections = new List<SlideGridSection>();
        var cardsByKey = new Dictionary<string, List<SlideGridCard>>();
        var absoluteIndex = 0;

        foreach (var key in song.Sequence)
        {
            if (!sectionsByKey.TryGetValue(key, out var section))
            {
                continue;
            }

            if (!cardsByKey.TryGetValue(key, out var cards))
            {
                cards = [];
                cardsByKey[key] = cards;
                sections.Add(new SlideGridSection(section.Key, section.Label, cards));
            }

            foreach (var slide in section.Slides)
            {
                cards.Add(new SlideGridCard(absoluteIndex, slide));
                absoluteIndex++;
            }
        }

        return sections;
    }

    public static IReadOnlyList<SlideGridSection> BuildSlideGrid(BibleVerseRecord verse)
    {
        var snapshot = FromVerse(verse);
        var cards = snapshot.Slides
            .Select((slide, index) => new SlideGridCard(index, slide))
            .ToList();

        return [new SlideGridSection(null, null, cards)];
    }

    public static PresentationItemSnapshot FromVerse(BibleVerseRecord verse)
    {
        var reference = $"{verse.Book} {verse.Chapter}:{verse.Verse}";

        if (Fits(verse.Text))
        {
            return new PresentationItemSnapshot(Guid.NewGuid(), 1, [new SlideSnapshot(reference, verse.Text)]);
        }

        var (first, second) = SplitNearCenter(verse.Text);

        return new PresentationItemSnapshot(
            Guid.NewGuid(),
            1,
            [
                new SlideSnapshot($"{reference} (1/2)", first),
                new SlideSnapshot($"{reference} (2/2)", second)
            ]);
    }

    private static bool Fits(string text)
    {
        var typeface = new Typeface(
            new System.Windows.Media.FontFamily("Segoe UI"),
            FontStyles.Normal,
            FontWeights.SemiBold,
            FontStretches.Normal);

        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            System.Windows.FlowDirection.LeftToRight,
            typeface,
            PublicOutputWindow.SlideFontSize,
            System.Windows.Media.Brushes.White,
            pixelsPerDip: 1.0) // FormattedText mide en unidades independientes del dispositivo, como el FontSize del XAML
        {
            TextAlignment = TextAlignment.Center,
            MaxTextWidth = PublicOutputWindow.SafeAreaWidth
        };

        return formatted.Height <= PublicOutputWindow.SlideMaxTextHeight;
    }

    private static (string First, string Second) SplitNearCenter(string text)
    {
        var center = text.Length / 2;
        var splitIndex = FindSplitIndex(text, center);

        return (text[..splitIndex].TrimEnd(), text[splitIndex..].TrimStart());
    }

    private static int FindSplitIndex(string text, int center)
    {
        var punctuationIndex = NearestIndex(text, center, char.IsPunctuation);
        if (punctuationIndex is int punctuation)
        {
            return punctuation + 1;
        }

        var whitespaceIndex = NearestIndex(text, center, char.IsWhiteSpace);
        return whitespaceIndex ?? center;
    }

    private static int? NearestIndex(string text, int center, Func<char, bool> predicate)
    {
        int? best = null;
        var bestDistance = int.MaxValue;

        for (var i = 0; i < text.Length; i++)
        {
            if (!predicate(text[i]))
            {
                continue;
            }

            var distance = Math.Abs(i - center);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }
}
