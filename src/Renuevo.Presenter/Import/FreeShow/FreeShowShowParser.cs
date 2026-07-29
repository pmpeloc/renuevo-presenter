using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Renuevo.Presenter.Library;
using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Import.FreeShow;

public static class FreeShowShowParser
{
    internal static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static SongDraft Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 2)
        {
            throw new FormatException("El archivo .show no tiene la forma esperada [id, show].");
        }

        var show = root.EnumerateArray().ElementAt(1).Deserialize<FreeShowShow>(JsonOptions)
            ?? throw new FormatException("El archivo .show no contiene un show válido.");

        return BuildDraft(show);
    }

    internal static SongDraft BuildDraft(FreeShowShow show)
    {
        var slides = show.Slides ?? [];
        var layouts = show.Layouts ?? [];

        var activeLayoutId = show.Settings?.ActiveLayout;
        var slideRefs = activeLayoutId is not null && layouts.TryGetValue(activeLayoutId, out var layout)
            ? layout.Slides ?? []
            : [];

        var sections = new List<SongSection>();
        var sectionKeys = new HashSet<string>();
        var sequence = new List<string>();

        foreach (var slideRef in slideRefs)
        {
            if (slideRef.Id is null || !slides.TryGetValue(slideRef.Id, out var slide))
            {
                continue;
            }

            sequence.Add(slideRef.Id);

            if (sectionKeys.Add(slideRef.Id))
            {
                var sectionSlides = new List<SlideSnapshot> { new(slideRef.Id, ExtractText(slide)) };

                foreach (var childId in slide.Children ?? [])
                {
                    if (slides.TryGetValue(childId, out var childSlide))
                    {
                        sectionSlides.Add(new SlideSnapshot(childId, ExtractText(childSlide)));
                    }
                }

                sections.Add(new SongSection(slideRef.Id, slide.Group ?? string.Empty, sectionSlides));
            }
        }

        var meta = show.Meta;

        return new SongDraft(
            show.Name,
            NormalizeOptional(meta?.Author),
            NormalizeOptional(meta?.Composer),
            NormalizeOptional(meta?.Publisher),
            NormalizeOptional(meta?.Copyright),
            NormalizeOptional(meta?.Ccli),
            ParseYear(meta?.Year),
            NormalizeOptional(meta?.Key),
            Category: null,
            sections,
            sequence);
    }

    private static string ExtractText(FreeShowSlide slide)
    {
        var builder = new StringBuilder();

        foreach (var item in slide.Items ?? [])
        {
            if (item.Lines is null)
            {
                continue;
            }

            foreach (var line in item.Lines)
            {
                foreach (var run in line.Text ?? [])
                {
                    builder.Append(run.Value);
                }

                builder.Append('\n');
            }
        }

        return builder.ToString().TrimEnd('\n');
    }

    private static int? ParseYear(string? year) =>
        int.TryParse(year, out var parsed) ? parsed : null;

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}

internal sealed record FreeShowShow(
    string Name,
    FreeShowShowSettings? Settings,
    FreeShowShowMeta? Meta,
    Dictionary<string, FreeShowSlide>? Slides,
    Dictionary<string, FreeShowLayout>? Layouts);

internal sealed record FreeShowShowSettings(string? ActiveLayout);

internal sealed record FreeShowShowMeta(
    string? Title,
    string? Artist,
    string? Author,
    string? Composer,
    string? Publisher,
    string? Copyright,
    [property: JsonPropertyName("CCLI")] string? Ccli,
    string? Year,
    string? Key);

internal sealed record FreeShowSlide(string? Group, List<FreeShowItem>? Items, List<string>? Children);

internal sealed record FreeShowItem(List<FreeShowLine>? Lines);

internal sealed record FreeShowLine(List<FreeShowTextRun>? Text);

internal sealed record FreeShowTextRun(string? Value);

internal sealed record FreeShowLayout(List<FreeShowSlideRef>? Slides);

internal sealed record FreeShowSlideRef(string? Id);
