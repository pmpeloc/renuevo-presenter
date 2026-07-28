using Renuevo.Presenter.Import.FreeShow;
using Xunit;

namespace Renuevo.Presenter.Tests.Import.FreeShow;

public sealed class FreeShowFileImportTests
{
    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Import", "fixtures", name);

    [Fact]
    public void ParseRoutesShowExtensionToSingleSongParser()
    {
        using var stream = File.OpenRead(FixturePath("sample.show"));

        var drafts = FreeShowFileImport.Parse(".show", stream);

        var draft = Assert.Single(drafts);
        Assert.Equal("Cuán Grande Es Él", draft.Title);
    }

    [Fact]
    public void ParseRoutesOtherExtensionsToProjectParser()
    {
        using var stream = File.OpenRead(FixturePath("sample.project"));

        var drafts = FreeShowFileImport.Parse(".fsproject", stream);

        Assert.Equal(2, drafts.Count);
    }
}
