using RenuevoPresenter.Host.Update;

namespace RenuevoPresenter.Host.Tests.Update;

public class AppUpdaterTests
{
    [Fact]
    public void Splash_WaitsForTheCheck_LongEnoughForASlowConnection_ButNotForever()
    {
        // Con 6 s de límite, el chequeo contra GitHub (≈4 s con buena conexión) se
        // abandonaba en conexiones lentas y la app nunca se actualizaba al abrir.
        Assert.True(AppUpdater.SplashShouldWait(UpdatePhase.Checking, 6_000));
        Assert.True(AppUpdater.SplashShouldWait(UpdatePhase.Checking, 14_000));
        // sin internet no se queda trabado en el splash
        Assert.False(AppUpdater.SplashShouldWait(UpdatePhase.Checking, 15_000));
    }

    [Fact]
    public void Splash_WaitsLongerWhileDownloading_ThenLetsTheOperatorIn()
    {
        Assert.True(AppUpdater.SplashShouldWait(UpdatePhase.Downloading, 60_000));
        Assert.True(AppUpdater.SplashShouldWait(UpdatePhase.Downloading, 170_000));
        // descarga muy lenta: la app abre y la actualización se aplica al cerrar
        Assert.False(AppUpdater.SplashShouldWait(UpdatePhase.Downloading, 180_000));
    }

    [Fact]
    public void Splash_OnlyMentionsUpdates_WhenThereIsOne_OrTheCheckIsSlow()
    {
        // el chequeo normal de cada arranque (~4 s) no muestra ningún cartel
        Assert.Equal("", AppUpdater.StatusText(UpdatePhase.Checking, null, 0));
        Assert.Equal("", AppUpdater.StatusText(UpdatePhase.Checking, null, 5_000));
        Assert.Equal("", AppUpdater.StatusText(UpdatePhase.Done, null, 3_000));
        // hay versión nueva: se avisa enseguida
        Assert.Equal("Descargando la versión 0.1.30…", AppUpdater.StatusText(UpdatePhase.Downloading, "0.1.30", 1_000));
        // conexión lenta: se explica por qué todavía no abrió
        Assert.Equal("Buscando actualizaciones…", AppUpdater.StatusText(UpdatePhase.Checking, null, 6_000));
    }

    [Fact]
    public void Splash_DoesNotWait_WhenThereIsNothingToDo()
    {
        Assert.False(AppUpdater.SplashShouldWait(UpdatePhase.Done, 0));
    }

    [Fact]
    public void RunningFromTheRepo_FinishesTheCheckRightAway()
    {
        var updater = new AppUpdater(null);

        updater.RunStartupUpdateAsync().Wait(TimeSpan.FromSeconds(10));

        Assert.Equal(UpdatePhase.Done, updater.Phase); // no instalada: nada que buscar
        Assert.Null(updater.ReadyVersion);
    }
}
