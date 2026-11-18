using RenuevoPresenter.Host.Pptx;

namespace RenuevoPresenter.Host.Tests.Pptx;

/// <summary>Integración real con PowerPoint COM (presente en esta máquina).</summary>
public class PowerPointControllerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));

    public PowerPointControllerTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // PowerPoint a veces retiene un handle un instante; no es un fallo del test
        }
    }

    [Fact]
    public async Task ExportStills_CreatesOnePngPerSlide()
    {
        if (!PowerPointController.IsAvailable())
        {
            return; // sin Office no hay pptx; la feature entera queda deshabilitada
        }

        var pptxPath = Path.Combine(_root, "muestra.pptx");
        CreateSamplePptx(pptxPath, slideCount: 3);
        using var controller = new PowerPointController();
        var outDir = Path.Combine(_root, "stills");

        var count = await controller.ExportStillsAsync(pptxPath, outDir);

        Assert.Equal(3, count);
        for (var i = 1; i <= 3; i++)
        {
            Assert.True(File.Exists(Path.Combine(outDir, $"{i}.png")), $"falta {i}.png");
        }
    }

    // La transición que elige el operador se le pone a cada diapositiva por COM (solo en memoria).
    [Fact]
    public void ApplyTransition_SetsTheChosenEffectOnEverySlide_AndLeavesTheFileAloneWithoutOne()
    {
        if (!PowerPointController.IsAvailable())
        {
            return;
        }

        var pptxPath = Path.Combine(_root, "transicion.pptx");
        CreateSamplePptx(pptxPath, slideCount: 2);
        dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application")!)!;
        try
        {
            dynamic presentation = app.Presentations.Open(pptxPath, ReadOnly: -1, Untitled: 0, WithWindow: 0);
            int original = presentation.Slides[1].SlideShowTransition.EntryEffect;

            PowerPointController.ApplyTransition(presentation, null);
            Assert.Equal(original, (int)presentation.Slides[1].SlideShowTransition.EntryEffect);

            PowerPointController.ApplyTransition(presentation, "fade");
            Assert.Equal(3849, (int)presentation.Slides[1].SlideShowTransition.EntryEffect); // ppEffectFadeSmoothly
            Assert.Equal(3849, (int)presentation.Slides[2].SlideShowTransition.EntryEffect);

            presentation.Saved = -1;
            presentation.Close();
        }
        finally
        {
            app.Quit();
        }
    }

    private static void CreateSamplePptx(string path, int slideCount)
    {
        var type = Type.GetTypeFromProgID("PowerPoint.Application")!;
        dynamic app = Activator.CreateInstance(type)!;
        try
        {
            dynamic presentation = app.Presentations.Add(0 /* msoFalse: sin ventana */);
            for (var i = 1; i <= slideCount; i++)
            {
                dynamic slide = presentation.Slides.Add(i, 12 /* ppLayoutBlank */);
                dynamic box = slide.Shapes.AddTextbox(1, 50, 50, 600, 100);
                box.TextFrame.TextRange.Text = $"Diapositiva {i}";
            }
            presentation.SaveAs(path);
            presentation.Close();
        }
        finally
        {
            app.Quit();
        }
    }
}
