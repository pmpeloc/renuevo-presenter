using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Import;

namespace RenuevoPresenter.Host.Tests.Import;

public class BibleImportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
    private readonly Database _db;

    private const string SampleXml =
        """
        <?xml version="1.0" encoding="UTF-8"?>
        <bible translation="Prueba">
          <testament name="Old">
            <book number="1">
              <chapter number="1">
                <verse number="1">En el principio creó Dios los cielos y la tierra.</verse>
                <verse number="2">Y la tierra estaba desordenada.</verse>
              </chapter>
              <chapter number="2">
                <verse number="1">Fueron acabados los cielos.</verse>
              </chapter>
            </book>
          </testament>
          <testament name="New">
            <book number="43">
              <chapter number="3">
                <verse number="16">Porque de tal manera amó Dios al mundo.</verse>
                <verse number="17">Porque no envió Dios a su Hijo para condenar.</verse>
              </chapter>
            </book>
          </testament>
        </bible>
        """;

    public BibleImportTests()
    {
        Directory.CreateDirectory(_root);
        _db = new Database(Path.Combine(_root, "test.db"));
        var xmlPath = Path.Combine(_root, "biblia.xml");
        File.WriteAllText(xmlPath, SampleXml);
        BibleImporter.Import(_db, xmlPath, code: "TEST", name: "Biblia de prueba");
    }

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private BibleStore Store => new(_db);

    [Fact]
    public void Import_RegistersVersionAndVerses()
    {
        var version = Assert.Single(Store.Versions());
        Assert.Equal("TEST", version.Code);
        Assert.Equal("Biblia de prueba", version.Name);
    }

    [Fact]
    public void Books_ReturnSpanishNamesAndChapterCounts()
    {
        var books = Store.Books("TEST");

        Assert.Equal(2, books.Count);
        Assert.Equal("Génesis", books[0].Name);
        Assert.Equal(2, books[0].Chapters);
        Assert.Equal("Juan", books[1].Name);
    }

    [Fact]
    public void Verses_ReturnsChapterInOrder()
    {
        var verses = Store.Verses("TEST", book: 1, chapter: 1);

        Assert.Equal(2, verses.Count);
        Assert.StartsWith("En el principio", verses[0].Text);
        Assert.Equal(2, verses[1].Verse);
    }

    [Fact]
    public void Import_IsRerunnable_WithoutDuplicating()
    {
        var xmlPath = Path.Combine(_root, "biblia.xml");
        BibleImporter.Import(_db, xmlPath, code: "TEST", name: "Biblia de prueba");

        Assert.Single(Store.Versions());
        Assert.Equal(2, Store.Verses("TEST", 1, 1).Count);
    }

    [Fact]
    public void Import_RejectsXmlWithDtd()
    {
        var evil = Path.Combine(_root, "evil.xml");
        File.WriteAllText(evil, "<?xml version=\"1.0\"?><!DOCTYPE bible [<!ENTITY x \"y\">]><bible></bible>");

        Assert.ThrowsAny<System.Xml.XmlException>(() => BibleImporter.Import(_db, evil, "EVIL", "x"));
    }

    [Fact]
    public void Search_ByReference_FindsBookChapterVerse()
    {
        var result = Store.Search("TEST", "juan 3:16");

        Assert.NotNull(result.Target);
        Assert.Equal(43, result.Target.Book);
        Assert.Equal(3, result.Target.Chapter);
        Assert.Equal(16, result.Target.Verse);
    }

    [Fact]
    public void Search_ByAbbreviation_Works()
    {
        var result = Store.Search("TEST", "jn 3");

        Assert.NotNull(result.Target);
        Assert.Equal(43, result.Target.Book);
        Assert.Equal(3, result.Target.Chapter);
        Assert.Null(result.Target.Verse);
    }

    [Fact]
    public void Search_ByText_MatchesIgnoringAccents()
    {
        var result = Store.Search("TEST", "amo dios");

        Assert.Null(result.Target);
        var match = Assert.Single(result.Matches);
        Assert.Equal(43, match.Book);
        Assert.Equal(16, match.Verse);
    }
}
