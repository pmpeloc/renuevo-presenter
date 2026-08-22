using System.Net;
using RenuevoPresenter.Host.Server;

namespace RenuevoPresenter.Host.Tests.Server;

public class AccessGateTests
{
    private static readonly IPAddress Loopback = IPAddress.Loopback;
    private static readonly IPAddress Lan = IPAddress.Parse("192.168.1.50");

    [Fact]
    public void Loopback_AlwaysAllowed_WithoutCode()
    {
        Assert.True(AccessGate.IsAllowed(Loopback, "/api/songs", cookie: null, churchCode: "1234"));
        Assert.True(AccessGate.IsAllowed(IPAddress.IPv6Loopback, "/ws", cookie: null, churchCode: "1234"));
    }

    [Fact]
    public void Lan_WithCorrectCookie_Allowed()
    {
        Assert.True(AccessGate.IsAllowed(Lan, "/api/songs", cookie: "1234", churchCode: "1234"));
    }

    [Fact]
    public void Lan_WithWrongOrMissingCookie_BlockedOnApiAndWs()
    {
        Assert.False(AccessGate.IsAllowed(Lan, "/api/songs", cookie: null, churchCode: "1234"));
        Assert.False(AccessGate.IsAllowed(Lan, "/api/projection/next", cookie: "9999", churchCode: "1234"));
        Assert.False(AccessGate.IsAllowed(Lan, "/ws", cookie: null, churchCode: "1234"));
    }

    [Fact]
    public void Lan_AuthEndpointAndStaticContent_AlwaysReachable()
    {
        Assert.True(AccessGate.IsAllowed(Lan, "/api/auth", cookie: null, churchCode: "1234"));
        Assert.True(AccessGate.IsAllowed(Lan, "/remote", cookie: null, churchCode: "1234"));
        Assert.True(AccessGate.IsAllowed(Lan, "/assets/index.js", cookie: null, churchCode: "1234"));
    }

    [Fact]
    public void Lan_WithoutConfiguredCode_IsBlocked()
    {
        // sin código configurado, la LAN no entra: negar por defecto
        Assert.False(AccessGate.IsAllowed(Lan, "/api/songs", cookie: null, churchCode: null));
        Assert.False(AccessGate.IsAllowed(Lan, "/api/songs", cookie: "", churchCode: ""));
    }
}
