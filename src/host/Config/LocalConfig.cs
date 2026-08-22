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

    // Código de iglesia: habilita remoto/editor desde la LAN (y en el futuro Supabase).
    public string? ChurchCode { get; set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RenuevoPresenter", "config.json");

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
