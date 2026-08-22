using System.Net;

namespace RenuevoPresenter.Host.Server;

/// <summary>
/// Control de acceso LAN: el equipo local siempre entra; otros dispositivos
/// necesitan el código de iglesia (cookie escrita una vez por dispositivo).
/// Solo se protegen datos y control (/api y /ws); los estáticos de la SPA
/// pasan para poder mostrar la pantalla de código.
/// </summary>
public static class AccessGate
{
    public const string CookieName = "renuevo-code";

    public static bool IsAllowed(IPAddress? remote, string path, string? cookie, string? churchCode)
    {
        if (remote is null || IPAddress.IsLoopback(remote))
        {
            return true;
        }
        var isProtected = path.StartsWith("/api", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/ws", StringComparison.OrdinalIgnoreCase);
        if (!isProtected || path.StartsWith("/api/auth", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return !string.IsNullOrEmpty(churchCode) && cookie == churchCode;
    }
}
