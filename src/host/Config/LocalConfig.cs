using System.Reflection;
using System.Text.Json;
using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Config;

public sealed class LocalConfig
{
    public string? PublicDevice { get; set; }
    public string? StageDevice { get; set; }
    public DisplaySettings? Display { get; set; }

    // false hasta que una página confirme decodificación HEVC; H.264 es el default seguro.
    public bool HevcSupported { get; set; }

    // Código de iglesia: habilita remoto/editor desde la LAN y valida en Supabase.
    public string? ChurchCode { get; set; }

    // Credenciales de Supabase (nunca en el repo): sin ellas la sync queda apagada.
    public string? SupabaseUrl { get; set; }
    public string? SupabaseAnonKey { get; set; }

    /// <summary>La nube a usar: la escrita en Ajustes o, si no hay, la que trae el instalador. Así en una
    /// compu nueva alcanza con el código de iglesia (que es lo que de verdad da permiso).</summary>
    public (string Url, string AnonKey)? Cloud(Func<string, string?>? builtIn = null)
    {
        builtIn ??= BuiltIn;
        var own = !string.IsNullOrEmpty(SupabaseUrl) && !string.IsNullOrEmpty(SupabaseAnonKey);
        var url = own ? SupabaseUrl : builtIn("SupabaseUrl");
        var key = own ? SupabaseAnonKey : builtIn("SupabaseAnonKey");
        return string.IsNullOrEmpty(url) || string.IsNullOrEmpty(key) ? null : (url, key);
    }

    private static string? BuiltIn(string name) => typeof(LocalConfig).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == name)?.Value;

    // Fuente de actualizaciones alternativa (carpeta o URL); vacío = GitHub Releases.
    public string? UpdateUrl { get; set; }

    // RENUEVO_CONFIG: los E2E usan su propio archivo y jamás tocan los ajustes reales del operador.
    public static string DefaultPath => Environment.GetEnvironmentVariable("RENUEVO_CONFIG") is { Length: > 0 } custom
        ? Path.GetFullPath(custom)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "config.json");

    public static LocalConfig Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
        {
            return new LocalConfig();
        }
        return JsonSerializer.Deserialize<LocalConfig>(File.ReadAllText(path)) ?? new LocalConfig();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
