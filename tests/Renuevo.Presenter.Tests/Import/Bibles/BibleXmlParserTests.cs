using System.Xml;
using Renuevo.Presenter.Import.Bibles;
using Xunit;

namespace Renuevo.Presenter.Tests.Import.Bibles;

public sealed class BibleXmlParserTests
{
    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    [Fact]
    public void ParsesValidBibleIntoVersionAndVerses()
    {
        using var stream = File.OpenRead(FixturePath("valid-bible.xml"));

        var (name, abbreviation, verses) = BibleXmlParser.Parse(stream);

        Assert.Equal("Reina Valera 1960", name);
        Assert.Equal("Reina Valera 1960", abbreviation);
        Assert.Equal(2, verses.Count);

        Assert.Equal("Génesis", verses[0].Book);
        Assert.Equal(0, verses[0].BookOrder);
        Assert.Equal(1, verses[0].Chapter);
        Assert.Equal(1, verses[0].Verse);
        Assert.Equal("En el principio creó Dios los cielos y la tierra.", verses[0].Text);

        Assert.Equal("Génesis", verses[1].Book);
        Assert.Equal(1, verses[1].Chapter);
        Assert.Equal(2, verses[1].Verse);
    }

    [Fact]
    public void MalformedXmlThrowsSpecificParseException()
    {
        using var stream = File.OpenRead(FixturePath("malformed-bible.xml"));

        Assert.Throws<XmlException>(() => BibleXmlParser.Parse(stream));
    }

    [Fact]
    public void DtdIsProhibitedAndExternalEntityIsNeverResolved()
    {
        using var stream = File.OpenRead(FixturePath("dtd-bible.xml"));

        var exception = Assert.Throws<XmlException>(() => BibleXmlParser.Parse(stream));

        // Si la entidad externa se hubiera intentado resolver, el error real sería de
        // E/S sobre ese archivo (que no existe), no un rechazo de la declaración DTD.
        Assert.DoesNotContain("this-file-should-never-be-read", exception.Message);
    }
}
