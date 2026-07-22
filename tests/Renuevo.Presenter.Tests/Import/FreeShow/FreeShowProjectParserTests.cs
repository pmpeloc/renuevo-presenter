using System.IO.Compression;
using Renuevo.Presenter.Import.FreeShow;
using Xunit;

namespace Renuevo.Presenter.Tests.Import.FreeShow;

public sealed class FreeShowProjectParserTests
{
    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    [Fact]
    public void ParsesDirectJsonIntoBatchOfSongDrafts()
    {
        using var stream = File.OpenRead(FixturePath("sample.project"));

        var drafts = FreeShowProjectParser.Parse(stream);

        Assert.Equal(2, drafts.Count);
        Assert.Equal("Cuán Grande Es Él", drafts[0].Title);
        Assert.Equal("14181", drafts[0].Ccli);
        Assert.Equal("Sublime Gracia", drafts[1].Title);
        Assert.Null(drafts[1].Ccli);
    }

    [Fact]
    public void ParsesZipWithDataJsonIntoBatchOfSongDrafts()
    {
        using var stream = File.OpenRead(FixturePath("sample-project.zip"));

        var drafts = FreeShowProjectParser.Parse(stream);

        Assert.Equal(2, drafts.Count);
        Assert.Equal("Cuán Grande Es Él", drafts[0].Title);
        Assert.Equal("14181", drafts[0].Ccli);
        Assert.Equal("Sublime Gracia", drafts[1].Title);
    }

    [Fact]
    public void RejectsZipEntryWithPathTraversalBeforeExtractingAnything()
    {
        using var maliciousZip = new MemoryStream();
        using (var archive = new ZipArchive(maliciousZip, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("../../evil.txt").Open()))
            {
                writer.Write("contenido que no debería escribirse en disco");
            }

            using (var writer = new StreamWriter(archive.CreateEntry("data.json").Open()))
            {
                writer.Write("{\"shows\":{}}");
            }
        }

        maliciousZip.Position = 0;

        Assert.Throws<InvalidDataException>(() => FreeShowProjectParser.Parse(maliciousZip));
    }
}
