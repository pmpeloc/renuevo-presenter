using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RenuevoPresenter.Host.Telemetry;

/// <summary>
/// Guarda cada sesión en un archivo y sube las últimas juntas a la nube, en un solo documento por
/// compu (app_settings 'telemetry_&lt;compu&gt;', sin tabla nueva). La marca "pendiente" queda en disco:
/// lo que no se pudo subir al cerrar (sin internet, corte de luz) sube la próxima vez.
/// </summary>
/// <param name="send">null: sin nube configurada, queda solo en esta compu.</param>
public sealed partial class TelemetryStore(string dir, string computer, Func<string, string, Task>? send)
{
    public const int KeepSessions = 10;

    private string PendingMark => Path.Combine(dir, "pending");

    public string Key { get; } = "telemetry_" + NotPlain().Replace(computer.ToLowerInvariant(), "-");

    public bool Pending => File.Exists(PendingMark);

    public void Save(TelemetrySession session)
    {
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, session.Start.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".json");
        var temp = file + ".tmp"; // un corte de luz a mitad de la escritura no arruina lo ya guardado
        File.WriteAllText(temp, JsonSerializer.Serialize(session, JsonSerializerOptions.Web));
        File.Move(temp, file, overwrite: true);
        File.WriteAllText(PendingMark, "");
        foreach (var old in Files().SkipLast(KeepSessions))
        {
            File.Delete(old);
        }
    }

    /// <summary>Nunca falla ni se queda esperando: si no llega a tiempo sigue pendiente.</summary>
    public async Task<bool> UploadAsync(TimeSpan limit)
    {
        if (send is null || !Directory.Exists(dir))
        {
            return false;
        }
        try
        {
            var sessions = new List<JsonElement>();
            foreach (var file in Files())
            {
                try
                {
                    sessions.Add(JsonSerializer.Deserialize<JsonElement>(await File.ReadAllTextAsync(file)));
                }
                catch (JsonException)
                {
                    // archivo cortado: se saltea
                }
            }
            await send(Key, JsonSerializer.Serialize(new { computer, sessions }, JsonSerializerOptions.Web)).WaitAsync(limit);
            File.Delete(PendingMark);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private IEnumerable<string> Files() => Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal);

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotPlain();
}
