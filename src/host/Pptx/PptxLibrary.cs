using System.Security.Cryptography;

namespace RenuevoPresenter.Host.Pptx;

/// <summary>Los PowerPoint guardados en esta compu: "hash.pptx" y una carpeta "hash" con sus imágenes.</summary>
public static class PptxLibrary
{
    public const string TitleFile = "title.txt";

    /// <summary>Guarda el archivo (lo mueve) y exporta sus diapositivas si todavía no estaban.</summary>
    public static async Task<(string Hash, int Count)> ImportAsync(
        string pptxDir, string source, string title, Func<string, string, Task<int>> exportStills)
    {
        string hash;
        await using (var stream = File.OpenRead(source))
        {
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
        }
        var finalPath = Path.Combine(pptxDir, $"{hash}.pptx");
        var isNew = !File.Exists(finalPath);
        if (isNew)
        {
            File.Move(source, finalPath);
        }
        else
        {
            File.Delete(source);
        }
        var stillsDir = Path.Combine(pptxDir, hash);
        var count = Directory.Exists(stillsDir) ? Directory.GetFiles(stillsDir, "*.png").Length : 0;
        if (count == 0)
        {
            try
            {
                count = await exportStills(finalPath, stillsDir);
            }
            catch
            {
                // PowerPoint no lo pudo abrir: que no quede una presentación vacía en la lista
                if (isNew)
                {
                    Delete(pptxDir, hash);
                }
                throw;
            }
        }
        Directory.CreateDirectory(stillsDir);
        await File.WriteAllTextAsync(Path.Combine(stillsDir, TitleFile), title);
        return (hash, count);
    }

    public static void Delete(string pptxDir, string hash)
    {
        File.Delete(Path.Combine(pptxDir, $"{hash}.pptx"));
        var stillsDir = Path.Combine(pptxDir, hash);
        if (Directory.Exists(stillsDir))
        {
            Directory.Delete(stillsDir, recursive: true);
        }
    }
}
