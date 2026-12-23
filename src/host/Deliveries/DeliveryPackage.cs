using System.IO.Compression;

namespace RenuevoPresenter.Host.Deliveries;

/// <summary>El archivo no es una presentación que se pueda abrir. El mensaje se muestra en el panel del sitio.</summary>
public sealed class InvalidDeliveryException(string message) : Exception(message);

/// <summary>Descomprime el .zip de una presentación HTML sin confiar en lo que declara.</summary>
public static class DeliveryPackage
{
    public const int MaxFiles = 500;
    public const long MaxBytes = 200L * 1024 * 1024;

    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    /// <summary>Ruta relativa segura, con '/' como separador; null si sale de la carpeta.</summary>
    public static string? SafePath(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        return parts.Any(p => p is "" or "." or ".." || p.IndexOfAny(InvalidChars) >= 0) ? null : string.Join('/', parts);
    }

    public static void Extract(string zipPath, string targetDir, int maxFiles = MaxFiles, long maxBytes = MaxBytes)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var files = zip.Entries
                .Where(e => !e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\'))
                .Where(e => !e.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal))
                .ToList();
            if (files.Count > maxFiles)
            {
                throw new InvalidDeliveryException("El .zip trae demasiados archivos.");
            }
            if (!files.Any(e => e.FullName.EndsWith(".html", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDeliveryException("El .zip no trae diapositivas.");
            }
            var left = maxBytes;
            var buffer = new byte[81920];
            foreach (var entry in files)
            {
                var path = SafePath(entry.FullName) ?? throw new InvalidDeliveryException("El .zip trae rutas inválidas.");
                var target = Path.Combine(targetDir, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var source = entry.Open();
                using var output = File.Create(target);
                int read;
                // se cuenta lo que sale de verdad: el tamaño que declara el .zip puede mentir
                while ((read = source.Read(buffer)) > 0)
                {
                    left -= read;
                    if (left < 0)
                    {
                        throw new InvalidDeliveryException("El .zip es demasiado grande al descomprimirlo.");
                    }
                    output.Write(buffer, 0, read);
                }
            }
        }
        catch (InvalidDataException)
        {
            throw new InvalidDeliveryException("El .zip no se puede abrir.");
        }
    }
}
