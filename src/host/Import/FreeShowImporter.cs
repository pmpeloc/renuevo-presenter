using System.Text;
using System.Text.Json;
using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Import;

public sealed record ParsedShow(string Title, IReadOnlyList<string> Slides);

public sealed record ImportResult(int Imported, int Skipped, IReadOnlyList<string> Errors);

/// <summary>
/// Importa canciones del formato .show de FreeShow (JSON [id, show]).
/// Las etiquetas de sección se descartan: quedan slides de texto plano.
/// Solo lee los archivos; nunca los modifica.
/// </summary>
public static class FreeShowImporter
{
    public static ParsedShow ParseShow(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var body = doc.RootElement[1];
        var title = body.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "";
        if (!body.TryGetProperty("slides", out var slides) || slides.ValueKind != JsonValueKind.Object)
        {
            return new ParsedShow(title, []);
        }

        var texts = new List<string>();
        foreach (var parentId in ParentOrder(body, slides))
        {
            if (!slides.TryGetProperty(parentId, out var parent))
            {
                continue;
            }
            AddSlideText(texts, parent);
            if (parent.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            {
                foreach (var childId in children.EnumerateArray())
                {
                    if (childId.GetString() is { } id && slides.TryGetProperty(id, out var child))
                    {
                        AddSlideText(texts, child);
                    }
                }
            }
        }
        return new ParsedShow(title, texts);
    }

    private static IEnumerable<string> ParentOrder(JsonElement body, JsonElement slides)
    {
        // El orden real vive en layouts[activeLayout].slides; sin layout, el orden del objeto.
        if (body.TryGetProperty("settings", out var settings)
            && settings.TryGetProperty("activeLayout", out var active)
            && body.TryGetProperty("layouts", out var layouts)
            && active.GetString() is { } layoutId
            && layouts.TryGetProperty(layoutId, out var layout)
            && layout.TryGetProperty("slides", out var ordered)
            && ordered.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in ordered.EnumerateArray())
            {
                if (entry.TryGetProperty("id", out var id) && id.GetString() is { } value)
                {
                    yield return value;
                }
            }
            yield break;
        }
        foreach (var slide in slides.EnumerateObject())
        {
            // solo los padres (group con valor); los hijos entran por children
            if (slide.Value.TryGetProperty("group", out var group) && group.ValueKind == JsonValueKind.String)
            {
                yield return slide.Name;
            }
        }
    }

    private static void AddSlideText(List<string> texts, JsonElement slide)
    {
        if (!slide.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return;
        }
        var builder = new StringBuilder();
        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Array)
            {
                continue;
            }
            foreach (var line in lines.EnumerateArray())
            {
                if (!line.TryGetProperty("text", out var runs) || runs.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }
                var lineText = string.Concat(runs.EnumerateArray()
                    .Select(run => run.TryGetProperty("value", out var v) ? v.GetString() ?? "" : ""));
                if (lineText.Trim().Length > 0)
                {
                    builder.AppendLine(lineText.Trim());
                }
            }
        }
        var text = builder.ToString().TrimEnd('\r', '\n');
        if (text.Length > 0)
        {
            texts.Add(text.Replace("\r\n", "\n"));
        }
    }

    public static ImportResult ImportDirectory(string directory, SongStore store)
    {
        var imported = 0;
        var skipped = 0;
        var errors = new List<string>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.show"))
        {
            try
            {
                var show = ParseShow(File.ReadAllText(file));
                if (show.Title.Trim().Length == 0 || show.Slides.Count == 0)
                {
                    errors.Add($"{Path.GetFileName(file)}: sin título o sin texto");
                    continue;
                }
                if (store.ExistsByTitle(show.Title))
                {
                    skipped++;
                    continue;
                }
                store.Create(show.Title.Trim(), string.Join("\n\n", show.Slides), notify: false);
                imported++;
            }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
            {
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }
        store.NotifyBulkChange();
        return new ImportResult(imported, skipped, errors);
    }
}
