using Renuevo.Presenter.Presentation;

namespace Renuevo.Presenter.Library;

public sealed class SongEditorSlide
{
    public SongEditorSlide(string id, string text)
    {
        Id = id;
        Text = text;
    }

    public string Id { get; }
    public string Text { get; set; }
}

public sealed class SongEditorSection
{
    public SongEditorSection(string key, string label)
    {
        Key = key;
        Label = label;
    }

    public string Key { get; }
    public string Label { get; set; }
    public List<SongEditorSlide> Slides { get; } = [];
}

public sealed class SongEditorModel
{
    public Guid? Id { get; private set; }
    public int? ExpectedRevision { get; private set; }
    public string Title { get; set; } = "";
    public string? Author { get; set; }
    public string? Composer { get; set; }
    public string? Publisher { get; set; }
    public string? Copyright { get; set; }
    public string? Ccli { get; set; }
    public int? Year { get; set; }
    public string? Key { get; set; }
    public string? Category { get; set; }
    public List<SongEditorSection> Sections { get; } = [];
    public List<string> Sequence { get; } = [];

    public static SongEditorModel Blank() => new();

    public static SongEditorModel FromRecord(SongRecord record)
    {
        var model = new SongEditorModel
        {
            Id = record.Id,
            ExpectedRevision = record.Revision,
            Title = record.Title,
            Author = record.Author,
            Composer = record.Composer,
            Publisher = record.Publisher,
            Copyright = record.Copyright,
            Ccli = record.Ccli,
            Year = record.Year,
            Key = record.Key,
            Category = record.Category
        };

        foreach (var section in record.Sections)
        {
            var editorSection = new SongEditorSection(section.Key, section.Label);
            foreach (var slide in section.Slides)
            {
                editorSection.Slides.Add(new SongEditorSlide(slide.Id, slide.Text));
            }

            model.Sections.Add(editorSection);
        }

        model.Sequence.AddRange(record.Sequence);

        return model;
    }

    public SongEditorSection AddSection(string label)
    {
        var section = new SongEditorSection(Guid.NewGuid().ToString(), label);
        Sections.Add(section);
        return section;
    }

    public SongEditorSlide AddSlide(SongEditorSection section, string text)
    {
        var slide = new SongEditorSlide(Guid.NewGuid().ToString(), text);
        section.Slides.Add(slide);
        return slide;
    }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(Title))
        {
            errors.Add("El título no puede estar vacío.");
        }

        if (Sections.Count == 0)
        {
            errors.Add("La canción debe tener al menos una sección.");
        }
        else if (Sections.Any(section => section.Slides.Count == 0))
        {
            errors.Add("Toda sección debe tener al menos una diapositiva.");
        }

        var sectionKeys = Sections.Select(section => section.Key).ToHashSet();
        if (Sequence.Any(key => !sectionKeys.Contains(key)))
        {
            errors.Add("La secuencia hace referencia a una sección que no existe.");
        }

        if (Sequence.Count == 0)
        {
            errors.Add("La secuencia no puede estar vacía.");
        }

        return errors;
    }

    public SongDraft ToDraft() => new(
        Title,
        Author,
        Composer,
        Publisher,
        Copyright,
        Ccli,
        Year,
        Key,
        Category,
        Sections
            .Select(section => new SongSection(
                section.Key,
                section.Label,
                section.Slides.Select(slide => new SlideSnapshot(slide.Id, slide.Text)).ToArray()))
            .ToArray(),
        Sequence.ToArray());
}
