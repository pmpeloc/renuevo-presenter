using RenuevoPresenter.Host.Import;

namespace RenuevoPresenter.Host.Tests.Import;

public class FreeShowImporterTests
{
    private const string Sample =
        """
        ["id123",{"name":"Prueba","settings":{"activeLayout":"lay1"},"slides":{
          "p1":{"group":"Verse","items":[{"lines":[
              {"text":[{"value":"linea uno"},{"value":" extra"}]},
              {"text":[{"value":"linea dos"}]}]}],"children":["c1"]},
          "c1":{"group":null,"items":[{"lines":[{"text":[{"value":"hijo uno"}]}]}]},
          "p2":{"group":"Chorus","items":[{"lines":[{"text":[{"value":"coro"}]}]}]}
        },"layouts":{"lay1":{"slides":[{"id":"p2"},{"id":"p1"}]}}}]
        """;

    [Fact]
    public void ParseShow_UsesLayoutOrder_AndExpandsChildren()
    {
        var show = FreeShowImporter.ParseShow(Sample);

        Assert.Equal("Prueba", show.Title);
        Assert.Equal(["coro", "linea uno extra\nlinea dos", "hijo uno"], show.Slides);
    }

    [Fact]
    public void ParseShow_WithoutLayout_FallsBackToSlideOrder()
    {
        const string sample =
            """
            ["x",{"name":"Sin layout","slides":{
              "a":{"group":"Verse","items":[{"lines":[{"text":[{"value":"uno"}]}]}]},
              "b":{"group":"Chorus","items":[{"lines":[{"text":[{"value":"dos"}]}]}]}
            }}]
            """;
        var show = FreeShowImporter.ParseShow(sample);

        Assert.Equal(["uno", "dos"], show.Slides);
    }

    [Fact]
    public void ParseShow_SkipsEmptySlides()
    {
        const string sample =
            """
            ["x",{"name":"Con vacíos","slides":{
              "a":{"group":"Verse","items":[{"lines":[{"text":[{"value":"  "}]}]}]},
              "b":{"group":"Chorus","items":[{"lines":[{"text":[{"value":"real"}]}]}]}
            }}]
            """;
        var show = FreeShowImporter.ParseShow(sample);

        Assert.Equal(["real"], show.Slides);
    }
}
