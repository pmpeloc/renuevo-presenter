using RenuevoPresenter.Host.Config;
using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Tests.Config;

public class LocalConfigTests
{
    [Fact]
    public void ConfigPathCanBeRedirected_SoE2ERunsNeverTouchTheRealSettings()
    {
        // Los E2E cambian el estilo de pantalla a cada rato. Si escribieran el config real,
        // la app instalada lo tomaría como un cambio del operador y lo sincronizaría a las otras compus.
        var dir = Path.Combine(Path.GetTempPath(), "renuevo-tests", Guid.NewGuid().ToString("N"));
        var custom = Path.Combine(dir, "config.json");
        Environment.SetEnvironmentVariable("RENUEVO_CONFIG", custom);
        try
        {
            Assert.Equal(custom, LocalConfig.DefaultPath);

            new LocalConfig { Display = DisplaySettings.Default with { Color = "#FFD400" } }.Save();

            Assert.True(File.Exists(custom));
            Assert.Equal("#FFD400", LocalConfig.Load().Display!.Color);
        }
        finally
        {
            Environment.SetEnvironmentVariable("RENUEVO_CONFIG", null);
            Directory.Delete(dir, recursive: true);
        }

        Assert.EndsWith(Path.Combine("RenuevoPresenter", "config.json"), LocalConfig.DefaultPath);
    }
}
