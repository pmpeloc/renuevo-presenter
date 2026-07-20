using Renuevo.Presenter;
using Xunit;

namespace Renuevo.Presenter.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void ApplicationAssemblyHasExpectedName()
    {
        Assert.Equal("Renuevo.Presenter", typeof(App).Assembly.GetName().Name);
    }
}
