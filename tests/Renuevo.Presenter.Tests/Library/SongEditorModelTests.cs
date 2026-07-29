using Renuevo.Presenter.Library;
using Renuevo.Presenter.Presentation;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

public sealed class SongEditorModelTests
{
    [Fact]
    public void BlankStartsEmpty()
    {
        var model = SongEditorModel.Blank();

        Assert.Equal("", model.Title);
        Assert.Empty(model.Sections);
        Assert.Empty(model.Sequence);
        Assert.Null(model.Id);
        Assert.Null(model.ExpectedRevision);
    }

    private static SongRecord SampleRecord() => new(
        Guid.NewGuid(),
        "Grande Es Tu Fidelidad",
        Author: "Thomas Chisholm",
        Composer: "William Runyan",
        Publisher: "Hope Publishing",
        Copyright: "1923",
        Ccli: "18723",
        Year: 1923,
        Key: "G",
        Category: "Alabanzas",
        Sections:
        [
            new SongSection("v1", "Verso 1",
                [new SlideSnapshot("v1-1", "Grande es tu fidelidad"), new SlideSnapshot("v1-2", "Oh Dios de mi Padre")]),
            new SongSection("c", "Coro", [new SlideSnapshot("c-1", "Oh Dios, grande es tu fidelidad")])
        ],
        Sequence: ["v1", "c", "v1", "c"],
        Revision: 3,
        UpdatedAt: DateTimeOffset.UtcNow,
        DeletedAt: null);

    [Fact]
    public void FromRecordCopiesAllFields()
    {
        var record = SampleRecord();

        var model = SongEditorModel.FromRecord(record);

        Assert.Equal(record.Id, model.Id);
        Assert.Equal(record.Revision, model.ExpectedRevision);
        Assert.Equal(record.Title, model.Title);
        Assert.Equal(record.Author, model.Author);
        Assert.Equal(record.Composer, model.Composer);
        Assert.Equal(record.Publisher, model.Publisher);
        Assert.Equal(record.Copyright, model.Copyright);
        Assert.Equal(record.Ccli, model.Ccli);
        Assert.Equal(record.Year, model.Year);
        Assert.Equal(record.Key, model.Key);
        Assert.Equal(record.Category, model.Category);

        Assert.Equal(record.Sections.Count, model.Sections.Count);
        for (var i = 0; i < record.Sections.Count; i++)
        {
            Assert.Equal(record.Sections[i].Key, model.Sections[i].Key);
            Assert.Equal(record.Sections[i].Label, model.Sections[i].Label);
            Assert.Equal(record.Sections[i].Slides.Count, model.Sections[i].Slides.Count);
            for (var j = 0; j < record.Sections[i].Slides.Count; j++)
            {
                Assert.Equal(record.Sections[i].Slides[j].Id, model.Sections[i].Slides[j].Id);
                Assert.Equal(record.Sections[i].Slides[j].Text, model.Sections[i].Slides[j].Text);
            }
        }

        Assert.Equal(record.Sequence, model.Sequence);
    }

    [Fact]
    public void AddSectionAndAddSlideGenerateUniqueKeys()
    {
        var model = SongEditorModel.Blank();

        var sectionA = model.AddSection("Verso 1");
        var sectionB = model.AddSection("Verso 1");

        Assert.NotEqual(sectionA.Key, sectionB.Key);
        Assert.Same(sectionA, model.Sections[0]);
        Assert.Same(sectionB, model.Sections[1]);

        var slideA = model.AddSlide(sectionA, "texto");
        var slideB = model.AddSlide(sectionA, "texto");

        Assert.NotEqual(slideA.Id, slideB.Id);
        Assert.Same(slideA, sectionA.Slides[0]);
        Assert.Same(slideB, sectionA.Slides[1]);
    }

    private static SongEditorModel ModelWithOneValidSection(string title)
    {
        var model = SongEditorModel.Blank();
        model.Title = title;
        var section = model.AddSection("Verso 1");
        model.AddSlide(section, "texto");
        model.Sequence.Add(section.Key);
        return model;
    }

    [Fact]
    public void ValidateRejectsEmptyTitle()
    {
        var model = ModelWithOneValidSection(title: "");

        var errors = model.Validate();

        Assert.Contains(errors, error => error.Contains("título", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateRejectsNoSectionsOrEmptySections()
    {
        var noSections = SongEditorModel.Blank();
        noSections.Title = "Canción";

        Assert.NotEmpty(noSections.Validate());

        var emptySection = SongEditorModel.Blank();
        emptySection.Title = "Canción";
        var section = emptySection.AddSection("Verso 1");
        emptySection.Sequence.Add(section.Key);

        Assert.NotEmpty(emptySection.Validate());
    }

    [Fact]
    public void ValidateRejectsSequenceReferencingUnknownSection()
    {
        var model = ModelWithOneValidSection("Canción");
        model.Sequence.Add("clave-inexistente");

        var errors = model.Validate();

        Assert.Contains(errors, error => error.Contains("secuencia", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateRejectsEmptySequence()
    {
        var model = SongEditorModel.Blank();
        model.Title = "Canción";
        var section = model.AddSection("Verso 1");
        model.AddSlide(section, "texto");

        var errors = model.Validate();

        Assert.Contains(errors, error => error.Contains("secuencia", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ToDraftProducesEquivalentSongDraft()
    {
        var record = SampleRecord();
        var model = SongEditorModel.FromRecord(record);

        var draft = model.ToDraft();

        Assert.Equal(record.Title, draft.Title);
        Assert.Equal(record.Author, draft.Author);
        Assert.Equal(record.Composer, draft.Composer);
        Assert.Equal(record.Publisher, draft.Publisher);
        Assert.Equal(record.Copyright, draft.Copyright);
        Assert.Equal(record.Ccli, draft.Ccli);
        Assert.Equal(record.Year, draft.Year);
        Assert.Equal(record.Key, draft.Key);
        Assert.Equal(record.Category, draft.Category);

        Assert.Equal(record.Sections.Count, draft.Sections.Count);
        for (var i = 0; i < record.Sections.Count; i++)
        {
            Assert.Equal(record.Sections[i].Key, draft.Sections[i].Key);
            Assert.Equal(record.Sections[i].Label, draft.Sections[i].Label);
            Assert.Equal(record.Sections[i].Slides.Count, draft.Sections[i].Slides.Count);
            for (var j = 0; j < record.Sections[i].Slides.Count; j++)
            {
                Assert.Equal(record.Sections[i].Slides[j].Id, draft.Sections[i].Slides[j].Id);
                Assert.Equal(record.Sections[i].Slides[j].Text, draft.Sections[i].Slides[j].Text);
            }
        }

        Assert.Equal(record.Sequence, draft.Sequence);
    }
}
