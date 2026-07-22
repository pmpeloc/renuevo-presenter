using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace Renuevo.Presenter.Import.Bibles;

public sealed record BibleVerseDraft(string Book, int BookOrder, int Chapter, int Verse, string Text);

public static class BibleXmlParser
{
    public static (string VersionName, string VersionAbbreviation, IReadOnlyList<BibleVerseDraft> Verses) Parse(Stream stream)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };

        using var reader = XmlReader.Create(stream, settings);
        var document = XDocument.Load(reader);

        var bible = document.Root;
        if (bible is null || bible.Name != "bible")
        {
            throw new FormatException("El XML no tiene la raíz 'bible' esperada por el esquema Beblia.");
        }

        var versionName = (string?)bible.Attribute("translation");
        if (string.IsNullOrWhiteSpace(versionName))
        {
            throw new FormatException("El elemento 'bible' no tiene el atributo 'translation' (nombre de versión).");
        }

        var verses = new List<BibleVerseDraft>();
        var bookOrder = 0;

        foreach (var book in bible.Elements("testament").Elements("book"))
        {
            var bookNumber = (string?)book.Attribute("number");
            if (string.IsNullOrWhiteSpace(bookNumber))
            {
                throw new FormatException("Un elemento 'book' no tiene el atributo 'number' requerido.");
            }

            var bookName = (string?)book.Attribute("name");
            var bookLabel = string.IsNullOrWhiteSpace(bookName) ? bookNumber : bookName;
            var currentBookOrder = bookOrder++;

            foreach (var chapter in book.Elements("chapter"))
            {
                var chapterNumber = ParseRequiredInt(chapter.Attribute("number"), "chapter");

                foreach (var verse in chapter.Elements("verse"))
                {
                    var verseNumber = ParseRequiredInt(verse.Attribute("number"), "verse");
                    verses.Add(new BibleVerseDraft(bookLabel, currentBookOrder, chapterNumber, verseNumber, verse.Value));
                }
            }
        }

        return (versionName, versionName, verses);
    }

    private static int ParseRequiredInt(XAttribute? attribute, string elementName)
    {
        if (attribute is null || !int.TryParse(attribute.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException($"Un elemento '{elementName}' no tiene un atributo 'number' numérico válido.");
        }

        return value;
    }
}
