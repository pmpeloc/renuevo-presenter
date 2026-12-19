using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Media;

/// <summary>Archivos de un medio en la carpeta de medios: {hash}.mp4, .jpg, .preview.mp4, .orig.*, .webp.</summary>
public static class MediaFiles
{
    /// <summary>
    /// Borra lo que se pueda; un archivo abierto (la salida o la vista previa lo estaban leyendo,
    /// FFmpeg lo está escribiendo) queda y lo levanta <see cref="SweepRemoved"/> más tarde.
    /// El hash puede venir de la nube: solo hex, así el patrón no sale de la carpeta de medios.
    /// </summary>
    public static void Delete(string mediaDir, string hash)
    {
        if (hash.Length == 0 || !hash.All(char.IsAsciiHexDigit) || !Directory.Exists(mediaDir))
        {
            return;
        }
        foreach (var path in Directory.GetFiles(mediaDir, $"{hash}.*"))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // sigue abierto: se borra en la próxima limpieza
            }
        }
    }

    /// <summary>Al arrancar: lo eliminado que dejó archivos trabados no ocupa disco para siempre.</summary>
    public static void SweepRemoved(MediaStore store, string mediaDir)
    {
        foreach (var hash in store.ListRemovedHashes())
        {
            Delete(mediaDir, hash);
        }
    }
}
