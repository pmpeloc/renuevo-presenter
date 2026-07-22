using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Renuevo.Presenter.Library;

namespace Renuevo.Presenter.Import.FreeShow;

public static class FreeShowProjectParser
{
    private const long MaxEntryBytes = 100L * 1024 * 1024;
    private const long MaxTotalBytes = 500L * 1024 * 1024;

    public static IReadOnlyList<SongDraft> Parse(Stream stream)
    {
        using var buffered = new MemoryStream();
        stream.CopyTo(buffered);
        buffered.Position = 0;

        var json = IsZip(buffered) ? ExtractDataJsonFromZip(buffered) : ReadAllText(buffered);

        return ParseJson(json);
    }

    private static bool IsZip(MemoryStream stream)
    {
        if (stream.Length < 4)
        {
            return false;
        }

        var buffer = stream.GetBuffer();
        return buffer[0] == 0x50 && buffer[1] == 0x4B && buffer[2] == 0x03 && buffer[3] == 0x04;
    }

    private static string ReadAllText(MemoryStream stream)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream, leaveOpen: true);
        return reader.ReadToEnd();
    }

    private static string ExtractDataJsonFromZip(MemoryStream zipStream)
    {
        zipStream.Position = 0;
        var tempDir = Directory.CreateTempSubdirectory("renuevo-freeshow-");

        try
        {
            using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);

            var root = tempDir.FullName.EndsWith(Path.DirectorySeparatorChar)
                ? tempDir.FullName
                : tempDir.FullName + Path.DirectorySeparatorChar;

            var entries = archive.Entries.Where(entry => !string.IsNullOrEmpty(entry.Name)).ToList();

            // Paso 1: validar TODAS las entradas (ruta y tamaño) antes de escribir nada a disco.
            long totalBytes = 0;
            foreach (var entry in entries)
            {
                var destinationPath = Path.GetFullPath(Path.Combine(tempDir.FullName, entry.FullName));
                if (!destinationPath.StartsWith(root, StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"La entrada '{entry.FullName}' del ZIP intenta escribir fuera del directorio de destino.");
                }

                if (entry.Length > MaxEntryBytes)
                {
                    throw new InvalidDataException($"La entrada '{entry.FullName}' del ZIP excede el tamaño máximo permitido por archivo.");
                }

                totalBytes += entry.Length;
                if (totalBytes > MaxTotalBytes)
                {
                    throw new InvalidDataException("El ZIP excede el tamaño total máximo permitido.");
                }
            }

            // Paso 2: recién ahora es seguro extraer.
            foreach (var entry in entries)
            {
                var destinationPath = Path.GetFullPath(Path.Combine(tempDir.FullName, entry.FullName));
                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);

                using var entryStream = entry.Open();
                using var fileStream = File.Create(destinationPath);
                CopyWithLimit(entryStream, fileStream, MaxEntryBytes);
            }

            var dataJsonPath = Path.Combine(tempDir.FullName, "data.json");
            if (!File.Exists(dataJsonPath))
            {
                throw new FormatException("El ZIP de .project no contiene data.json.");
            }

            return File.ReadAllText(dataJsonPath);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    private static void CopyWithLimit(Stream source, Stream destination, long limit)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;

        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw new InvalidDataException("Una entrada del ZIP excede el tamaño máximo permitido durante la extracción.");
            }

            destination.Write(buffer, 0, read);
        }
    }

    private static IReadOnlyList<SongDraft> ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (!root.TryGetProperty("shows", out var showsElement) || showsElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var drafts = new List<SongDraft>();
        foreach (var showProperty in showsElement.EnumerateObject())
        {
            var show = showProperty.Value.Deserialize<FreeShowShow>(FreeShowShowParser.JsonOptions);
            if (show is null)
            {
                continue;
            }

            drafts.Add(FreeShowShowParser.BuildDraft(show));
        }

        return drafts;
    }
}
