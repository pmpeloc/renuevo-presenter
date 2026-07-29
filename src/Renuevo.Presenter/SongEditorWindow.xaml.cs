using System.Globalization;
using System.Windows;
using Renuevo.Presenter.Library;

namespace Renuevo.Presenter;

public partial class SongEditorWindow : Window
{
    private readonly SongEditorModel _model;
    private readonly SongLibrary _songLibrary;
    private bool _isLoadingSlideText;

    public SongEditorWindow(SongEditorModel model, SongLibrary songLibrary)
    {
        InitializeComponent();
        _model = model;
        _songLibrary = songLibrary;
        Title = _model.Id is null ? "Nueva canción" : "Editar canción";
        DeleteSongButton.Visibility = _model.Id is null ? Visibility.Collapsed : Visibility.Visible;
        LoadMetadataFields();
        RefreshSections(_model.Sections.FirstOrDefault()?.Key);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        SaveMetadataFields();

        var errors = _model.Validate();
        if (errors.Count > 0)
        {
            System.Windows.MessageBox.Show(
                this,
                string.Join("\n", errors),
                "No se pudo guardar",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var draft = _model.ToDraft();
        try
        {
            if (_model.Id is null)
            {
                _songLibrary.Create(draft);
            }
            else
            {
                _songLibrary.Update(_model.Id.Value, _model.ExpectedRevision!.Value, draft);
            }
        }
        catch (ConcurrencyException exception)
        {
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "No se pudo guardar",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnDeleteSong(object sender, RoutedEventArgs e)
    {
        if (_model.Id is not { } id)
        {
            return;
        }

        var result = System.Windows.MessageBox.Show(
            this,
            "¿Eliminar esta canción? Esta acción no se puede deshacer.",
            "Eliminar canción",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        _songLibrary.Delete(id);
        DialogResult = true;
    }

    private void LoadMetadataFields()
    {
        TitleTextBox.Text = _model.Title;
        AuthorTextBox.Text = _model.Author ?? "";
        ComposerTextBox.Text = _model.Composer ?? "";
        PublisherTextBox.Text = _model.Publisher ?? "";
        CopyrightTextBox.Text = _model.Copyright ?? "";
        CcliTextBox.Text = _model.Ccli ?? "";
        YearTextBox.Text = _model.Year?.ToString(CultureInfo.InvariantCulture) ?? "";
        KeyTextBox.Text = _model.Key ?? "";
        CategoryTextBox.Text = _model.Category ?? "";
    }

    private void SaveMetadataFields()
    {
        _model.Title = TitleTextBox.Text;
        _model.Author = NullIfEmpty(AuthorTextBox.Text);
        _model.Composer = NullIfEmpty(ComposerTextBox.Text);
        _model.Publisher = NullIfEmpty(PublisherTextBox.Text);
        _model.Copyright = NullIfEmpty(CopyrightTextBox.Text);
        _model.Ccli = NullIfEmpty(CcliTextBox.Text);
        _model.Year = int.TryParse(YearTextBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year)
            ? year
            : null;
        _model.Key = NullIfEmpty(KeyTextBox.Text);
        _model.Category = NullIfEmpty(CategoryTextBox.Text);
    }

    private static string? NullIfEmpty(string text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private void RefreshSections(string? selectedKey)
    {
        var sections = _model.Sections.ToArray();
        SectionsListBox.ItemsSource = sections;
        SectionsListBox.SelectedItem = selectedKey is null
            ? null
            : sections.FirstOrDefault(section => section.Key == selectedKey);
        RefreshSlides(null);

        SequenceSectionComboBox.ItemsSource = sections;
        if (SequenceSectionComboBox.SelectedItem is null && sections.Length > 0)
        {
            SequenceSectionComboBox.SelectedIndex = 0;
        }

        RefreshSequence(null);
    }

    private void RefreshSequence(int? selectedIndex)
    {
        var sectionsByKey = _model.Sections.ToDictionary(section => section.Key);
        var rows = _model.Sequence
            .Select((key, index) => new SequenceRow(
                index,
                sectionsByKey.TryGetValue(key, out var section) ? section.Label : "(sección eliminada)"))
            .ToArray();

        SequenceListBox.ItemsSource = rows;
        SequenceListBox.SelectedIndex = selectedIndex is int index && index >= 0 && index < rows.Length
            ? index
            : -1;
    }

    private void OnAddToSequence(object sender, RoutedEventArgs e)
    {
        if (SequenceSectionComboBox.SelectedItem is not SongEditorSection section)
        {
            return;
        }

        _model.Sequence.Add(section.Key);
        RefreshSequence(_model.Sequence.Count - 1);
    }

    private void OnRemoveFromSequence(object sender, RoutedEventArgs e)
    {
        if (SequenceListBox.SelectedItem is not SequenceRow row)
        {
            return;
        }

        _model.Sequence.RemoveAt(row.Index);
        RefreshSequence(null);
    }

    private void OnMoveSequenceItemUp(object sender, RoutedEventArgs e) => MoveSelectedSequenceItem(-1);

    private void OnMoveSequenceItemDown(object sender, RoutedEventArgs e) => MoveSelectedSequenceItem(1);

    private void MoveSelectedSequenceItem(int offset)
    {
        if (SequenceListBox.SelectedItem is not SequenceRow row)
        {
            return;
        }

        var target = row.Index + offset;
        if (target < 0 || target >= _model.Sequence.Count)
        {
            return;
        }

        (_model.Sequence[row.Index], _model.Sequence[target]) = (_model.Sequence[target], _model.Sequence[row.Index]);
        RefreshSequence(target);
    }

    private void OnSectionSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        RefreshSlides(null);

    private void RefreshSlides(string? selectedSlideId)
    {
        if (SectionsListBox.SelectedItem is not SongEditorSection section)
        {
            SlidesListBox.ItemsSource = Array.Empty<SlideRow>();
            SetSlideTextBox(null);
            return;
        }

        var rows = section.Slides.Select(slide => new SlideRow(slide, Preview(slide.Text))).ToArray();
        SlidesListBox.ItemsSource = rows;
        SlidesListBox.SelectedItem = selectedSlideId is null
            ? null
            : rows.FirstOrDefault(row => row.Slide.Id == selectedSlideId);
    }

    private void OnSlideSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        SetSlideTextBox(SlidesListBox.SelectedItem as SlideRow);

    private void SetSlideTextBox(SlideRow? row)
    {
        _isLoadingSlideText = true;
        SlideTextBox.IsEnabled = row is not null;
        SlideTextBox.Text = row?.Slide.Text ?? "";
        _isLoadingSlideText = false;
    }

    private void OnSlideTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_isLoadingSlideText)
        {
            return;
        }

        if (SlidesListBox.SelectedItem is SlideRow row)
        {
            row.Slide.Text = SlideTextBox.Text;
        }
    }

    private void OnAddSection(object sender, RoutedEventArgs e)
    {
        if (PromptForText("Nueva sección", "Nombre de la sección:") is not { } label ||
            string.IsNullOrWhiteSpace(label))
        {
            return;
        }

        var section = _model.AddSection(label.Trim());
        RefreshSections(section.Key);
    }

    private void OnRemoveSection(object sender, RoutedEventArgs e)
    {
        if (SectionsListBox.SelectedItem is not SongEditorSection section)
        {
            return;
        }

        _model.Sections.Remove(section);
        _model.Sequence.RemoveAll(key => key == section.Key);
        RefreshSections(_model.Sections.FirstOrDefault()?.Key);
    }

    private void OnMoveSectionUp(object sender, RoutedEventArgs e) => MoveSelectedSection(-1);

    private void OnMoveSectionDown(object sender, RoutedEventArgs e) => MoveSelectedSection(1);

    private void MoveSelectedSection(int offset)
    {
        if (SectionsListBox.SelectedItem is not SongEditorSection section)
        {
            return;
        }

        MoveItem(_model.Sections, section, offset);
        RefreshSections(section.Key);
    }

    private void OnAddSlide(object sender, RoutedEventArgs e)
    {
        if (SectionsListBox.SelectedItem is not SongEditorSection section)
        {
            return;
        }

        var slide = _model.AddSlide(section, "");
        RefreshSlides(slide.Id);
    }

    private void OnRemoveSlide(object sender, RoutedEventArgs e)
    {
        if (SectionsListBox.SelectedItem is not SongEditorSection section ||
            SlidesListBox.SelectedItem is not SlideRow row)
        {
            return;
        }

        section.Slides.Remove(row.Slide);
        RefreshSlides(section.Slides.FirstOrDefault()?.Id);
    }

    private void OnMoveSlideUp(object sender, RoutedEventArgs e) => MoveSelectedSlide(-1);

    private void OnMoveSlideDown(object sender, RoutedEventArgs e) => MoveSelectedSlide(1);

    private void MoveSelectedSlide(int offset)
    {
        if (SectionsListBox.SelectedItem is not SongEditorSection section ||
            SlidesListBox.SelectedItem is not SlideRow row)
        {
            return;
        }

        MoveItem(section.Slides, row.Slide, offset);
        RefreshSlides(row.Slide.Id);
    }

    private static void MoveItem<T>(List<T> list, T item, int offset)
    {
        var index = list.IndexOf(item);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= list.Count)
        {
            return;
        }

        (list[index], list[target]) = (list[target], list[index]);
    }

    private static string Preview(string text)
    {
        var firstLine = text.Split('\n')[0].Trim();
        return firstLine.Length > 60 ? firstLine[..60] + "…" : firstLine;
    }

    private string? PromptForText(string title, string label)
    {
        var textBox = new System.Windows.Controls.TextBox { Margin = new Thickness(0, 8, 0, 12) };
        var okButton = new System.Windows.Controls.Button
        {
            Content = "Aceptar", Padding = new Thickness(12, 6, 12, 6), IsDefault = true
        };
        var cancelButton = new System.Windows.Controls.Button
        {
            Content = "Cancelar", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0), IsCancel = true
        };

        var buttons = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };
        buttons.Children.Add(cancelButton);
        buttons.Children.Add(okButton);

        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = label });
        panel.Children.Add(textBox);
        panel.Children.Add(buttons);

        var dialog = new Window
        {
            Title = title,
            Width = 360,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Content = panel
        };

        okButton.Click += (_, _) => dialog.DialogResult = true;
        textBox.Loaded += (_, _) => textBox.Focus();

        return dialog.ShowDialog() == true ? textBox.Text : null;
    }

    private sealed record SlideRow(SongEditorSlide Slide, string Preview);

    private sealed record SequenceRow(int Index, string Label);
}
