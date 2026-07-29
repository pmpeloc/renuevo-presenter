using Microsoft.Win32;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Renuevo.Presenter.Diagnostics;
using Renuevo.Presenter.Displays;
using Renuevo.Presenter.Ffmpeg;
using Renuevo.Presenter.Import.Bibles;
using Renuevo.Presenter.Import.FreeShow;
using Renuevo.Presenter.Library;
using Renuevo.Presenter.Media;
using Renuevo.Presenter.Outputs;
using Renuevo.Presenter.Presentation;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfRangeBase = System.Windows.Controls.Primitives.RangeBase;
using WpfSelector = System.Windows.Controls.Primitives.Selector;
using WpfTextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;

namespace Renuevo.Presenter;

public partial class MainWindow : Window
{
    private readonly MonitorService _monitorService = new();
    private readonly ProjectionMetrics _metrics;
    private readonly PresentationSession _session;
    private readonly SongLibrary _songLibrary;
    private readonly PlaylistLibrary _playlistLibrary;
    private readonly BibleLibrary _bibleLibrary;
    private readonly MediaLibrary _mediaLibrary;
    private readonly MediaNormalizationQueue _mediaNormalizationQueue;
    private readonly string _mediaRootDirectory;
    private readonly DispatcherTimer _songSearchTimer;
    private readonly DispatcherTimer _mediaListTimer;
    private readonly DispatcherTimer _mirrorClockTimer;
    private PlaylistRecord? _playlist;
    private PublicOutputWindow? _publicOutput;
    private StageOutputWindow? _stageOutput;
    private string? _publicOutputDeviceName;
    private string? _stageOutputDeviceName;
    private string _publicCloseStatus = "Cerrada";
    private string _stageCloseStatus = "Cerrada";
    private CancellationTokenSource? _backgroundChangeCancellation;
    private bool _hasBackgroundPlayback;
    private SongSummary? _selectedSong;
    private IReadOnlyList<SlideGridSection> _loadedSections = [];
    private readonly List<(System.Windows.Controls.Button Button, SlideGridCard Card)> _slideGridButtons = [];
    private readonly System.Windows.Media.Brush _liveBrush;
    private readonly System.Windows.Media.Brush _nextBrush;
    private readonly System.Windows.Media.Brush _dividerCardBrush;

    public MainWindow()
    {
        InitializeComponent();
        _liveBrush = (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource("LiveBrush");
        _nextBrush = (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource("NextBrush");
        _dividerCardBrush = (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource("DividerBrush");
        _metrics = new ProjectionMetrics(Dispatcher);
        _metrics.SnapshotUpdated += OnMetricsUpdated;
        MetricsText.Text = _metrics.Snapshot.Summary;
        ContentRendered += OnContentRendered;
        var app = (App)System.Windows.Application.Current;
        _session = app.Session;
        _songLibrary = app.SongLibrary;
        _playlistLibrary = app.PlaylistLibrary;
        _bibleLibrary = app.BibleLibrary;
        _mediaLibrary = app.MediaLibrary;
        _mediaNormalizationQueue = app.MediaNormalizationQueue;
        _mediaRootDirectory = app.MediaRootDirectory;
        _songSearchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _songSearchTimer.Tick += OnSongSearchTimerTick;
        _mediaListTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _mediaListTimer.Tick += OnMediaListTimerTick;
        _mirrorClockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _mirrorClockTimer.Tick += OnMirrorClockTimerTick;
        DataContext = _session;
        _session.PropertyChanged += OnSessionPropertyChanged;
        ApplyMirrorBlackout();
        ApplyMirrorTextCleared();
        ApplyMirrorBackgroundCleared();
        MirrorStageClockText.Text = DateTime.Now.ToString("HH:mm");
        _mirrorClockTimer.Start();
        SearchSongs();
        RefreshBibleVersions();
        RefreshPlaylists();
        RefreshMediaList();
        _mediaListTimer.Start();
        RefreshDisplays();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        RebuildSlideGrid();
    }

    private void OnDisplaySelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        UpdateOpenOutputsButton();

    private void OnSongSearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _songSearchTimer.Stop();
        _songSearchTimer.Start();
    }

    private void OnSongSearchTimerTick(object? sender, EventArgs e)
    {
        _songSearchTimer.Stop();
        SearchSongs();
    }

    private void SearchSongs()
    {
        var songs = _songLibrary.Search(SongSearchTextBox.Text);
        SongResultsListBox.ItemsSource = songs
            .GroupBy(song => string.IsNullOrWhiteSpace(song.Category) ? "Sin categoría" : song.Category)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new SongCategoryGroup(group.Key, group.ToArray()))
            .ToArray();

        _selectedSong = null;
        UpdateSongAddToPlaylistButton();
        EditSongButton.IsEnabled = false;
    }

    private void OnSongGroupSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.ListBox listBox)
        {
            return;
        }

        if (listBox.SelectedItem is SongSummary song)
        {
            // Set before clearing siblings below: clearing a sibling's SelectedItem fires this
            // same handler re-entrantly for that sibling, and its "else" branch below must see
            // the new selection already in place to know the old one isn't current anymore.
            _selectedSong = song;

            // Each category renders its own ListBox (Expander per group), so selecting a song in
            // one must clear any selection left over in the others - otherwise two rows could
            // stay highlighted at once with no single "current" song.
            foreach (var sibling in FindVisualChildren<System.Windows.Controls.ListBox>(SongResultsListBox))
            {
                if (!ReferenceEquals(sibling, listBox))
                {
                    sibling.SelectedItem = null;
                }
            }
        }
        else if (e.RemovedItems.Count > 0 && ReferenceEquals(e.RemovedItems[0], _selectedSong))
        {
            _selectedSong = null;
        }

        UpdateSongAddToPlaylistButton();
        EditSongButton.IsEnabled = _selectedSong is not null;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        var childCount = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < childCount; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed)
            {
                yield return typed;
            }

            foreach (var descendant in FindVisualChildren<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private void UpdateSongAddToPlaylistButton() =>
        SongAddToPlaylistButton.IsEnabled = _playlist is not null && _selectedSong is not null;

    private void OnNewSong(object sender, RoutedEventArgs e)
    {
        var editor = new SongEditorWindow(SongEditorModel.Blank(), _songLibrary) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            SearchSongs();
        }

        FocusOperatorSurface();
    }

    private void OnEditSong(object sender, RoutedEventArgs e)
    {
        if (_selectedSong is { } selected &&
            _songLibrary.Find(selected.Id) is SongRecord song)
        {
            var editor = new SongEditorWindow(SongEditorModel.FromRecord(song), _songLibrary) { Owner = this };
            if (editor.ShowDialog() == true)
            {
                SearchSongs();
            }
        }

        FocusOperatorSurface();
    }

    private void RefreshBibleVersions()
    {
        var versions = _bibleLibrary.ListVersions();
        BibleVersionComboBox.ItemsSource = versions;
        BibleVersionComboBox.SelectedItem = versions.FirstOrDefault();
    }

    private void OnBibleVersionSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var books = BibleVersionComboBox.SelectedItem is BibleVersionRecord version
            ? _bibleLibrary.ListBooks(version.Id)
            : Array.Empty<string>();
        BibleBookComboBox.ItemsSource = books;
        BibleBookComboBox.SelectedItem = books.FirstOrDefault();
        ClearBibleVerses();
    }

    private void OnBibleBookSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        ClearBibleVerses();

    private void OnSearchBibleChapter(object sender, RoutedEventArgs e)
    {
        if (BibleVersionComboBox.SelectedItem is not BibleVersionRecord version ||
            BibleBookComboBox.SelectedItem is not string book)
        {
            ClearBibleVerses();
            ShowBibleError("Seleccione una versión y un libro.");
            return;
        }

        if (!int.TryParse(BibleChapterTextBox.Text, out var chapter) || chapter <= 0)
        {
            ClearBibleVerses();
            ShowBibleError("Ingrese un capítulo entero positivo.");
            return;
        }

        try
        {
            var verses = _bibleLibrary.FindVerses(version.Id, book, chapter);
            BibleVersesListBox.ItemsSource = verses;
            UpdateBibleAddToPlaylistButton();
            if (verses.Count == 0)
            {
                ShowBibleError("No se encontraron versículos para esa referencia.");
            }
        }
        catch (Exception exception)
        {
            ClearBibleVerses();
            ShowBibleError(exception.Message);
        }
    }

    private void OnBibleVerseSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        UpdateBibleAddToPlaylistButton();

    private void UpdateBibleAddToPlaylistButton() =>
        BibleAddToPlaylistButton.IsEnabled = _playlist is not null &&
                                              BibleVersesListBox.SelectedItem is BibleVerseRecord;

    private void ClearBibleVerses()
    {
        BibleVersesListBox.ItemsSource = Array.Empty<BibleVerseRecord>();
        UpdateBibleAddToPlaylistButton();
    }

    private void OnAddBibleVerseToPlaylist(object sender, RoutedEventArgs e)
    {
        if (_playlist is { } playlist && BibleVersesListBox.SelectedItem is BibleVerseRecord verse)
        {
            try
            {
                var item = _playlistLibrary.AddItem(
                    playlist.Id,
                    new PlaylistItemDraft(
                        "bible_verse",
                        $"{verse.VersionId}/{verse.Book}/{verse.Chapter}/{verse.Verse}"));
                OpenPlaylist(playlist.Id, item.Id);
            }
            catch (Exception exception)
            {
                ShowBibleError(exception.Message);
            }
        }

        FocusOperatorSurface();
    }

    private void OnLoadBibleVerseNow(object sender, RoutedEventArgs e)
    {
        if (BibleVersesListBox.SelectedItem is not BibleVerseRecord verse)
        {
            ShowBibleError("Seleccione un versículo.");
            return;
        }

        try
        {
            _session.Load(PresentationSnapshotBuilder.FromVerse(verse));
            _loadedSections = PresentationSnapshotBuilder.BuildSlideGrid(verse);
            RebuildSlideGrid();
        }
        catch (Exception exception)
        {
            ShowBibleError(exception.Message);
        }

        FocusOperatorSurface();
    }

    private void ShowBibleError(string message) =>
        System.Windows.MessageBox.Show(
            this,
            message,
            "Biblia",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

    private void RefreshPlaylists(Guid? selectedPlaylistId = null)
    {
        var playlists = _playlistLibrary.List();
        var id = selectedPlaylistId ?? _playlist?.Id;
        var selected = id is Guid
            ? playlists.FirstOrDefault(playlist => playlist.Id == id)
            : playlists.FirstOrDefault();

        PlaylistComboBox.ItemsSource = playlists;
        PlaylistComboBox.SelectedItem = selected;
        if (selected is null)
        {
            ClearPlaylist();
        }
    }

    private void OnPlaylistSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PlaylistComboBox.SelectedItem is PlaylistSummary selected)
        {
            OpenPlaylist(selected.Id);
        }
        else
        {
            ClearPlaylist();
        }
    }

    private void OnCreatePlaylist(object sender, RoutedEventArgs e)
    {
        var name = PlaylistNameTextBox.Text.Trim();
        if (name.Length == 0)
        {
            PlaylistNameTextBox.Focus();
            return;
        }

        var playlist = _playlistLibrary.Create(name);
        PlaylistNameTextBox.Clear();
        RefreshPlaylists(playlist.Id);
        FocusOperatorSurface();
    }

    private void OnAddSongToPlaylist(object sender, RoutedEventArgs e)
    {
        if (_playlist is { } playlist && _selectedSong is { } song)
        {
            var item = _playlistLibrary.AddItem(
                playlist.Id,
                new PlaylistItemDraft("song", song.Id.ToString()));
            OpenPlaylist(playlist.Id, item.Id);
        }

        FocusOperatorSurface();
    }

    private void OpenPlaylist(Guid playlistId, Guid? selectedItemId = null)
    {
        if (_playlistLibrary.Find(playlistId) is not { } playlist)
        {
            ClearPlaylist();
            return;
        }

        _playlist = playlist;
        var items = playlist.Items
            .Select(item => new PlaylistItemDisplay(item, ResolvePlaylistItemTitle(item)))
            .ToArray();
        PlaylistItemsListBox.ItemsSource = items;
        PlaylistItemsListBox.SelectedItem = selectedItemId is Guid id
            ? items.FirstOrDefault(item => item.Item.Id == id)
            : null;
        UpdateSongAddToPlaylistButton();
        UpdateBibleAddToPlaylistButton();
    }

    private void ClearPlaylist()
    {
        _playlist = null;
        PlaylistItemsListBox.ItemsSource = Array.Empty<PlaylistItemDisplay>();
        UpdateSongAddToPlaylistButton();
        UpdateBibleAddToPlaylistButton();
    }

    private string ResolvePlaylistItemTitle(PlaylistItemRecord item)
    {
        if (item.ItemType == "song" &&
            Guid.TryParse(item.ItemRef, out var songId) &&
            _songLibrary.Find(songId) is { DeletedAt: null } song)
        {
            return song.Title;
        }

        if (item.ItemType == "bible_verse" && FindVerse(item.ItemRef) is { } verse)
        {
            var abbreviation = _bibleLibrary.ListVersions()
                .FirstOrDefault(version => version.Id == verse.VersionId)?.Abbreviation;
            return $"{abbreviation} {verse.Book} {verse.Chapter}:{verse.Verse}".TrimStart();
        }

        return $"Elemento no disponible · {item.ItemRef}";
    }

    private BibleVerseRecord? FindVerse(string itemRef)
    {
        var parts = itemRef.Split('/');
        if (parts.Length != 4 ||
            !Guid.TryParse(parts[0], out var versionId) ||
            !int.TryParse(parts[2], out var chapter) ||
            !int.TryParse(parts[3], out var verseNumber))
        {
            return null;
        }

        return _bibleLibrary.FindVerses(versionId, parts[1], chapter)
            .FirstOrDefault(verse => verse.Verse == verseNumber);
    }

    private void OnMovePlaylistItemUp(object sender, RoutedEventArgs e)
    {
        MovePlaylistItem(-1);
        FocusOperatorSurface();
    }

    private void OnMovePlaylistItemDown(object sender, RoutedEventArgs e)
    {
        MovePlaylistItem(1);
        FocusOperatorSurface();
    }

    private void MovePlaylistItem(int offset)
    {
        if (_playlist is not { } playlist ||
            PlaylistItemsListBox.SelectedItem is not PlaylistItemDisplay selected)
        {
            return;
        }

        var itemIds = playlist.Items.Select(item => item.Id).ToList();
        var index = itemIds.IndexOf(selected.Item.Id);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= itemIds.Count)
        {
            return;
        }

        (itemIds[index], itemIds[target]) = (itemIds[target], itemIds[index]);
        _playlistLibrary.Reorder(playlist.Id, itemIds);
        OpenPlaylist(playlist.Id, selected.Item.Id);
    }

    private void OnRemovePlaylistItem(object sender, RoutedEventArgs e)
    {
        if (_playlist is { } playlist &&
            PlaylistItemsListBox.SelectedItem is PlaylistItemDisplay selected)
        {
            _playlistLibrary.RemoveItem(playlist.Id, selected.Item.Id);
            OpenPlaylist(playlist.Id);
        }

        FocusOperatorSurface();
    }

    private void OnLoadPlaylistItem(object sender, RoutedEventArgs e) => LoadSelectedPlaylistItem();

    private void OnPlaylistItemDoubleClick(object sender, MouseButtonEventArgs e) => LoadSelectedPlaylistItem();

    private void LoadSelectedPlaylistItem()
    {
        if (PlaylistItemsListBox.SelectedItem is not PlaylistItemDisplay selected)
        {
            return;
        }

        try
        {
            if (selected.Item.ItemType == "song" &&
                Guid.TryParse(selected.Item.ItemRef, out var songId) &&
                _songLibrary.Find(songId) is { DeletedAt: null } song)
            {
                _session.Load(PresentationSnapshotBuilder.FromSong(song));
                _loadedSections = PresentationSnapshotBuilder.BuildSlideGrid(song);
                RebuildSlideGrid();
            }
            else if (selected.Item.ItemType == "bible_verse" &&
                     FindVerse(selected.Item.ItemRef) is { } verse)
            {
                _session.Load(PresentationSnapshotBuilder.FromVerse(verse));
                _loadedSections = PresentationSnapshotBuilder.BuildSlideGrid(verse);
                RebuildSlideGrid();
            }
            else
            {
                ShowPlaylistItemError("La referencia guardada ya no es válida.");
            }
        }
        catch (Exception exception)
        {
            ShowPlaylistItemError(exception.Message);
        }

        FocusOperatorSurface();
    }

    private void ShowPlaylistItemError(string message) =>
        System.Windows.MessageBox.Show(
            this,
            message,
            "No se pudo cargar el elemento",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);

    private void OnLoadSongNow(object sender, RoutedEventArgs e)
    {
        if (_selectedSong is { } selected && _songLibrary.Find(selected.Id) is SongRecord song)
        {
            _session.Load(PresentationSnapshotBuilder.FromSong(song));
            _loadedSections = PresentationSnapshotBuilder.BuildSlideGrid(song);
            RebuildSlideGrid();
        }

        FocusOperatorSurface();
    }

    private void UpdateOpenOutputsButton() =>
        OpenOutputsButton.IsEnabled = DisplaySelection.CanOpenOutputs(
            PublicDisplayCombo.SelectedItem as DisplayDescriptor,
            StageDisplayCombo.SelectedItem as DisplayDescriptor);

    private void OnOpenOutputs(object sender, RoutedEventArgs e)
    {
        var displays = _monitorService.GetDisplays();
        var publicDisplay = DisplaySelection.Find(
            displays,
            (PublicDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName);
        var stageDisplay = DisplaySelection.Find(
            displays,
            (StageDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName);

        if (!DisplaySelection.CanOpenOutputs(publicDisplay, stageDisplay))
        {
            RefreshDisplays();
            FocusOperatorSurface();
            return;
        }

        if (publicDisplay is not null)
        {
            OpenPublicOutput(publicDisplay);
        }

        if (stageDisplay is not null)
        {
            OpenStageOutput(stageDisplay);
        }

        FocusOperatorSurface();
    }

    private void OpenPublicOutput(DisplayDescriptor display)
    {
        if (_publicOutput is not null &&
            string.Equals(_publicOutputDeviceName, display.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ClosePublicOutput("Cerrada");
        try
        {
            _publicOutput = new PublicOutputWindow(_session);
            _publicOutput.Closed += OnPublicOutputClosed;
            _publicOutput.BackgroundPlayer.PlaybackFailed += OnBackgroundPlaybackFailed;
            _publicOutput.BackgroundPlayer.LayerAOpacityChanged += OnMirrorPublicLayerAOpacityChanged;
            _publicOutput.BackgroundPlayer.LayerBOpacityChanged += OnMirrorPublicLayerBOpacityChanged;
            MirrorPublicLayerA.Fill = _publicOutput.BackgroundPlayer.LayerABrush;
            MirrorPublicLayerB.Fill = _publicOutput.BackgroundPlayer.LayerBBrush;
            _publicOutputDeviceName = display.DeviceName;
            _monitorService.Place(_publicOutput, display);
            _publicOutput.Show();
            ConfigureBackgroundAudio();
            _hasBackgroundPlayback = false;
            PublicStatusText.Text = $"Abierta: {display.DeviceName}";
            NotifyMediaQueueOutputsChanged();
            WarmUpBackgroundPlayer();
        }
        catch (Exception exception)
        {
            ClosePublicOutput("No se pudo abrir");
            ShowOutputError("No se pudo abrir la salida pública", exception);
        }
    }

    // Fire-and-forget: warms up the Media Foundation pipeline using any already-normalized
    // medium, so the operator's first real "Reproducir" click doesn't pay the one-time cold-start
    // cost (measured separately, see task-29 report). BackgroundPlayer.WarmUpAsync never throws.
    private void WarmUpBackgroundPlayer()
    {
        var warmUpPath = _mediaLibrary.List().FirstOrDefault(record => record.MasterPath is not null)?.MasterPath;
        if (warmUpPath is not null)
        {
            _ = BackgroundPlayer.WarmUpAsync(new Uri(warmUpPath));
        }
    }

    private void OpenStageOutput(DisplayDescriptor display)
    {
        if (_stageOutput is not null &&
            string.Equals(_stageOutputDeviceName, display.DeviceName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        CloseStageOutput("Cerrada");
        try
        {
            _stageOutput = new StageOutputWindow(_session);
            _stageOutput.Closed += OnStageOutputClosed;
            _stageOutputDeviceName = display.DeviceName;
            _monitorService.Place(_stageOutput, display);
            _stageOutput.Show();
            StageStatusText.Text = $"Abierta: {display.DeviceName}";
            NotifyMediaQueueOutputsChanged();
        }
        catch (Exception exception)
        {
            CloseStageOutput("No se pudo abrir");
            ShowOutputError("No se pudo abrir la salida de escenario", exception);
        }
    }

    private void OnPrevious(object sender, RoutedEventArgs e)
    {
        MeasurePresentationChange(_session.MovePrevious);
        FocusOperatorSurface();
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        MeasurePresentationChange(_session.MoveNext);
        FocusOperatorSurface();
    }

    private void OnBlackout(object sender, RoutedEventArgs e)
    {
        _session.SetPublicBlackout(!_session.IsPublicBlackout);
        FocusOperatorSurface();
    }

    private void OnClearText(object sender, RoutedEventArgs e)
    {
        _session.SetPublicTextCleared(!_session.IsPublicTextCleared);
        FocusOperatorSurface();
    }

    private void OnClearBackground(object sender, RoutedEventArgs e)
    {
        _session.SetPublicBackgroundCleared(!_session.IsPublicBackgroundCleared);
        FocusOperatorSurface();
    }

    // Espejo PÚBLICO EN VIVO (Task 4): replica en el mirror el mismo estado de blackout/texto/fondo
    // que PublicOutputWindow aplica a la salida real, a partir de las mismas propiedades de
    // _session (ver PublicOutputWindow.xaml.cs para el patrón original).
    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PresentationSession.IsPublicBlackout):
                ApplyMirrorBlackout();
                break;
            case nameof(PresentationSession.IsPublicTextCleared):
                ApplyMirrorTextCleared();
                break;
            case nameof(PresentationSession.IsPublicBackgroundCleared):
                ApplyMirrorBackgroundCleared();
                break;
            case nameof(PresentationSession.Current):
            case nameof(PresentationSession.Next):
                UpdateSlideGridHighlight();
                break;
        }
    }

    // Grilla de diapositivas (Task 5): RebuildSlideGrid reconstruye TODO el árbol visual y sólo se
    // llama tras _session.Load (los 4 call sites que arman _loadedSections) y una vez en el
    // constructor. UpdateSlideGridHighlight, en cambio, corre en cada cambio de Current/Next (ej.
    // Siguiente/Anterior/clicks) y sólo recolorea los botones ya cacheados en _slideGridButtons -
    // si reconstruyéramos el TabControl en cada navegación, la pestaña seleccionada se resetearía a
    // la primera en medio de la canción.
    private void RebuildSlideGrid()
    {
        _slideGridButtons.Clear();

        if (_loadedSections.Count > 1)
        {
            var tabControl = new System.Windows.Controls.TabControl();
            foreach (var section in _loadedSections)
            {
                tabControl.Items.Add(new System.Windows.Controls.TabItem
                {
                    Header = section.Label,
                    Content = BuildSlideGridPanel(section.Cards)
                });
            }

            SlideGridHost.Content = tabControl;
        }
        else
        {
            var cards = _loadedSections.Count == 1 ? _loadedSections[0].Cards : [];
            SlideGridHost.Content = BuildSlideGridPanel(cards);
        }

        UpdateSlideGridHighlight();
    }

    private System.Windows.Controls.WrapPanel BuildSlideGridPanel(IReadOnlyList<SlideGridCard> cards)
    {
        var panel = new System.Windows.Controls.WrapPanel();

        foreach (var card in cards)
        {
            var button = new System.Windows.Controls.Button
            {
                Content = new System.Windows.Controls.TextBlock
                {
                    Text = $"{card.AbsoluteIndex + 1}. {card.Slide.Text}",
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 160
                },
                Width = 170,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(8),
                Tag = card
            };
            button.Click += OnSlideGridCardClick;
            panel.Children.Add(button);
            _slideGridButtons.Add((button, card));
        }

        return panel;
    }

    // Se compara por índice absoluto (card.AbsoluteIndex), no por identidad del SlideSnapshot: dos
    // llamadas separadas a PresentationSnapshotBuilder.FromVerse (una para _session.Load, otra para
    // BuildSlideGrid) producen instancias SlideSnapshot distintas para el mismo versículo, y una
    // sección de canción repetida en Sequence (Verso-Coro-Verso-Coro) reutiliza el MISMO objeto
    // SlideSnapshot en más de una tarjeta - ReferenceEquals fallaba en ambos casos.
    private void UpdateSlideGridHighlight()
    {
        foreach (var (button, card) in _slideGridButtons)
        {
            if (card.AbsoluteIndex == _session.CurrentIndex)
            {
                button.BorderBrush = _liveBrush;
                button.BorderThickness = new Thickness(2);
            }
            else if (card.AbsoluteIndex == _session.CurrentIndex + 1)
            {
                button.BorderBrush = _nextBrush;
                button.BorderThickness = new Thickness(2);
            }
            else
            {
                button.BorderBrush = _dividerCardBrush;
                button.BorderThickness = new Thickness(1);
            }
        }
    }

    private void OnSlideGridCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: SlideGridCard card })
        {
            _session.MoveTo(card.AbsoluteIndex);
        }

        FocusOperatorSurface();
    }

    private void ApplyMirrorBlackout() =>
        MirrorPublicBlackoutLayer.Visibility = _session.IsPublicBlackout ? Visibility.Visible : Visibility.Collapsed;

    private void ApplyMirrorTextCleared() =>
        MirrorPublicTextLayer.Visibility = _session.IsPublicTextCleared ? Visibility.Collapsed : Visibility.Visible;

    private void ApplyMirrorBackgroundCleared() =>
        MirrorPublicBackgroundLayer.Visibility = _session.IsPublicBackgroundCleared ? Visibility.Collapsed : Visibility.Visible;

    private void OnMirrorClockTimerTick(object? sender, EventArgs e) =>
        MirrorStageClockText.Text = DateTime.Now.ToString("HH:mm");

    private async void OnPlayMedia(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: Guid mediaId } &&
            _mediaLibrary.Find(mediaId) is { Status: "ready" or "optimizing" } media)
        {
            var lowPowerProfile = LowPowerProfileRadioButton.IsChecked == true;
            if (ResolvePlaybackPath(media, lowPowerProfile, _mediaLibrary) is { } path)
            {
                await PlayBackgroundMediaAsync(path);
                return;
            }
        }

        FocusOperatorSurface();
    }

    private async Task PlayBackgroundMediaAsync(string filePath)
    {
        if (_publicOutput is null)
        {
            System.Windows.MessageBox.Show(
                this,
                "Abra las salidas para reproducir.",
                "Salidas cerradas",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            FocusOperatorSurface();
            return;
        }

        _backgroundChangeCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _backgroundChangeCancellation = cancellation;
        var output = _publicOutput;
        var source = new Uri(filePath);
        var mode = SmoothTransitionCheckBox.IsChecked == true
            ? BackgroundTransitionMode.Smooth
            : BackgroundTransitionMode.Compatible;
        FocusOperatorSurface();

        try
        {
            ConfigureBackgroundAudio();
            if (_hasBackgroundPlayback)
            {
                await output.BackgroundPlayer.TransitionToAsync(
                    source,
                    mode,
                    TimeSpan.FromMilliseconds(mode == BackgroundTransitionMode.Smooth ? 400 : 800),
                    cancellation.Token);
            }
            else
            {
                await output.BackgroundPlayer.PlayAsync(source, cancellation.Token);
            }

            cancellation.Token.ThrowIfCancellationRequested();
            if (ReferenceEquals(output, _publicOutput))
            {
                _hasBackgroundPlayback = output.BackgroundPlayer.HasOpenMedia;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "No se pudo reproducir el fondo",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            if (ReferenceEquals(_backgroundChangeCancellation, cancellation))
            {
                _backgroundChangeCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private void OnBackgroundAudioChanged(object sender, RoutedEventArgs e) =>
        ConfigureBackgroundAudio();

    private void ConfigureBackgroundAudio()
    {
        if (_publicOutput is not { } output)
        {
            return;
        }

        output.BackgroundPlayer.Volume = VolumeSlider.Value / 100;
        output.BackgroundPlayer.IsMuted = MuteCheckBox.IsChecked != false;
    }

    // Replica en el mirror la opacidad real de cada capa de BackgroundPlayer (Task 1), sin crear
    // ningún MediaPlayer/BackgroundPlayer adicional: MirrorPublicLayerA/B ya comparten el brush de
    // _publicOutput.BackgroundPlayer (asignado en OpenPublicOutput), sólo falta la opacidad porque
    // BackgroundPlayer la aplica sobre sus propios Rectangle internos, no sobre los del mirror.
    private void OnMirrorPublicLayerAOpacityChanged(object? sender, double opacity) =>
        MirrorPublicLayerA.Opacity = opacity;

    private void OnMirrorPublicLayerBOpacityChanged(object? sender, double opacity) =>
        MirrorPublicLayerB.Opacity = opacity;

    private void OnBackgroundPlaybackFailed(object? sender, ExceptionEventArgs eventArgs)
    {
        if (_publicOutput is not { } output ||
            !ReferenceEquals(sender, output.BackgroundPlayer))
        {
            return;
        }

        _backgroundChangeCancellation?.Cancel();
        _hasBackgroundPlayback = false;
        System.Windows.MessageBox.Show(
            this,
            eventArgs.ErrorException.Message,
            "Se detuvo el fondo",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private async void OnImportMedia(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Medios (*.mp4;*.jpg;*.jpeg;*.png)|*.mp4;*.jpg;*.jpeg;*.png" +
                     "|Video MP4 (*.mp4)|*.mp4|Imágenes (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
        {
            FocusOperatorSurface();
            return;
        }

        try
        {
            await MediaImporter.ImportAsync(_mediaLibrary, dialog.FileName, _mediaRootDirectory, FfmpegTools.FfprobePath);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "No se pudo importar el medio",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        RefreshMediaList();
        FocusOperatorSurface();
    }

    private void OnImportFreeShow(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Archivos de FreeShow (*.show;*.fsproject;*.zip)|*.show;*.fsproject;*.zip",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
        {
            FocusOperatorSurface();
            return;
        }

        IReadOnlyList<SongDraft> drafts;
        try
        {
            using var stream = System.IO.File.OpenRead(dialog.FileName);
            drafts = FreeShowFileImport.Parse(System.IO.Path.GetExtension(dialog.FileName), stream);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "No se pudo importar de FreeShow",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            FocusOperatorSurface();
            return;
        }

        var rows = FreeShowFileImport.BuildRows(FreeShowImportPreview.Evaluate(_songLibrary, drafts));
        var preview = new FreeShowImportPreviewWindow(rows) { Owner = this };
        if (preview.ShowDialog() == true)
        {
            foreach (var row in preview.SelectedRows)
            {
                _songLibrary.Create(row.Draft);
            }

            SearchSongs();
        }

        FocusOperatorSurface();
    }

    private void OnImportBible(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Archivos XML (*.xml)|*.xml",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
        {
            FocusOperatorSurface();
            return;
        }

        try
        {
            using var stream = System.IO.File.OpenRead(dialog.FileName);
            var (versionName, versionAbbreviation, verses) = BibleXmlParser.Parse(stream);
            _bibleLibrary.Import(versionName, versionAbbreviation, verses);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "No se pudo importar la Biblia",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            FocusOperatorSurface();
            return;
        }

        RefreshBibleVersions();
        FocusOperatorSurface();
    }

    private void OnRetryMedia(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: Guid mediaId })
        {
            _mediaLibrary.EnqueueJob(mediaId, "master");
            RefreshMediaList();
        }

        FocusOperatorSurface();
    }

    private void OnMediaListTimerTick(object? sender, EventArgs e) => RefreshMediaList();

    private void RefreshMediaList()
    {
        var selectedId = (MediaListBox.SelectedItem as MediaListItem)?.Record.Id;
        var items = _mediaLibrary.List().Select(ToMediaListItem).ToArray();
        MediaListBox.ItemsSource = items;
        MediaListBox.SelectedItem = selectedId is Guid id
            ? items.FirstOrDefault(item => item.Record.Id == id)
            : null;
    }

    private static MediaListItem ToMediaListItem(MediaRecord record) => new(
        record,
        System.IO.Path.GetFileName(record.OriginalPath),
        MediaStatusLabel(record.Status),
        record.Status == "failed" ? Visibility.Visible : Visibility.Collapsed,
        record.Status is "ready" or "optimizing" ? Visibility.Visible : Visibility.Collapsed);

    private static string MediaStatusLabel(string status) => status switch
    {
        "pending" => "Pendiente",
        "processing" => "Procesando",
        "ready" => "Listo",
        "optimizing" => "Optimizando",
        "failed" => "Error",
        _ => status,
    };

    /// <summary>
    /// Decide qué archivo reproducir para un medio según el perfil elegido, encolando la
    /// generación de la variante 720p on-demand si aún no existe y no hay un job en curso.
    /// Es un método puro (sin estado de UI) para poder probarlo directamente sin instanciar
    /// esta ventana WPF; internal por el mismo InternalsVisibleTo ya declarado en
    /// Ffmpeg/ProcessRunner.cs.
    /// </summary>
    internal static string? ResolvePlaybackPath(MediaRecord media, bool lowPowerProfile, MediaLibrary mediaLibrary)
    {
        if (!lowPowerProfile)
        {
            return media.MasterPath;
        }

        if (media.Variant720pPath is not null)
        {
            return media.Variant720pPath;
        }

        if (media.Status == "ready")
        {
            mediaLibrary.EnqueueVariantJob(media.Id);
        }

        return media.MasterPath;
    }

    private void NotifyMediaQueueOutputsChanged() =>
        _mediaNormalizationQueue.NotifyOutputsChanged(_publicOutput is not null || _stageOutput is not null);

    private void FocusOperatorSurface()
    {
        Activate();
        OperatorSurface.Focus();
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (HasInteractiveFocus())
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
                MeasurePresentationChange(_session.MovePrevious);
                break;
            case Key.Right:
            case Key.Space:
                MeasurePresentationChange(_session.MoveNext);
                break;
            case Key.B:
                _session.SetPublicBlackout(!_session.IsPublicBlackout);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void MeasurePresentationChange(Func<bool> change) =>
        _metrics.MeasureChange(change);

    private void OnContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnContentRendered;
        _metrics.RecordStartup(((App)System.Windows.Application.Current).CompleteStartupMeasurement());
    }

    private void OnMetricsUpdated(ProjectionMetricsSnapshot snapshot) =>
        MetricsText.Text = snapshot.Summary;

    private void OnCopyMetrics(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(_metrics.Snapshot.Summary);
            CopyMetricsButton.ToolTip = "Resumen copiado";
        }
        catch (ExternalException)
        {
            CopyMetricsButton.ToolTip = "El portapapeles está ocupado; intente otra vez";
        }
    }

    private static bool HasInteractiveFocus()
    {
        for (var element = Keyboard.FocusedElement as DependencyObject;
             element is not null;
             element = element is Visual or System.Windows.Media.Media3D.Visual3D
                 ? VisualTreeHelper.GetParent(element)
                 : LogicalTreeHelper.GetParent(element))
        {
            if (element is WpfButtonBase or WpfRangeBase or WpfSelector or WpfTextBoxBase)
            {
                return true;
            }
        }

        return false;
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted)
        {
            Dispatcher.BeginInvoke(RefreshDisplays);
        }
    }

    private void RefreshDisplays()
    {
        var publicSelection = (PublicDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName;
        var stageSelection = (StageDisplayCombo.SelectedItem as DisplayDescriptor)?.DeviceName;
        var displays = _monitorService.GetDisplays();
        var externalDisplays = displays.Where(display => !display.IsPrimary).ToArray();

        PublicDisplayCombo.ItemsSource = externalDisplays;
        StageDisplayCombo.ItemsSource = externalDisplays;
        PublicDisplayCombo.SelectedItem = DisplaySelection.Find(externalDisplays, publicSelection);
        StageDisplayCombo.SelectedItem = DisplaySelection.Find(externalDisplays, stageSelection);

        if (_publicOutputDeviceName is { } publicDeviceName)
        {
            var assignedDisplay = DisplaySelection.Find(displays, publicDeviceName);
            if (assignedDisplay is null)
            {
                ClosePublicOutput("Pantalla desconectada");
            }
            else if (_publicOutput is { } publicOutput)
            {
                try
                {
                    _monitorService.Place(publicOutput, assignedDisplay);
                }
                catch (Exception exception)
                {
                    ClosePublicOutput("No se pudo recolocar");
                    ShowOutputError("No se pudo recolocar la salida pública", exception);
                }
            }
        }

        if (_stageOutputDeviceName is { } stageDeviceName)
        {
            var assignedDisplay = DisplaySelection.Find(displays, stageDeviceName);
            if (assignedDisplay is null)
            {
                CloseStageOutput("Pantalla desconectada");
            }
            else if (_stageOutput is { } stageOutput)
            {
                try
                {
                    _monitorService.Place(stageOutput, assignedDisplay);
                }
                catch (Exception exception)
                {
                    CloseStageOutput("No se pudo recolocar");
                    ShowOutputError("No se pudo recolocar la salida de escenario", exception);
                }
            }
        }

        NotifyMediaQueueOutputsChanged();
    }

    private void ShowOutputError(string title, Exception exception) =>
        System.Windows.MessageBox.Show(
            this,
            exception.Message,
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Error);

    private void ClosePublicOutput(string status)
    {
        _backgroundChangeCancellation?.Cancel();
        if (_publicOutput is null)
        {
            _publicOutputDeviceName = null;
            PublicStatusText.Text = status;
            UpdateOpenOutputsButton();
            NotifyMediaQueueOutputsChanged();
            return;
        }

        _publicCloseStatus = status;
        _publicOutput.Close();
        NotifyMediaQueueOutputsChanged();
    }

    private void CloseStageOutput(string status)
    {
        if (_stageOutput is null)
        {
            _stageOutputDeviceName = null;
            StageStatusText.Text = status;
            UpdateOpenOutputsButton();
            NotifyMediaQueueOutputsChanged();
            return;
        }

        _stageCloseStatus = status;
        _stageOutput.Close();
        NotifyMediaQueueOutputsChanged();
    }

    private void OnPublicOutputClosed(object? sender, EventArgs e)
    {
        if (sender is not PublicOutputWindow output || !ReferenceEquals(output, _publicOutput))
        {
            return;
        }

        output.Closed -= OnPublicOutputClosed;
        output.BackgroundPlayer.PlaybackFailed -= OnBackgroundPlaybackFailed;
        output.BackgroundPlayer.LayerAOpacityChanged -= OnMirrorPublicLayerAOpacityChanged;
        output.BackgroundPlayer.LayerBOpacityChanged -= OnMirrorPublicLayerBOpacityChanged;
        MirrorPublicLayerA.Fill = null;
        MirrorPublicLayerA.Opacity = 0;
        MirrorPublicLayerB.Fill = null;
        MirrorPublicLayerB.Opacity = 0;
        _backgroundChangeCancellation?.Cancel();
        _publicOutput = null;
        _publicOutputDeviceName = null;
        _hasBackgroundPlayback = false;
        PublicStatusText.Text = _publicCloseStatus;
        _publicCloseStatus = "Cerrada";
        UpdateOpenOutputsButton();
        NotifyMediaQueueOutputsChanged();
    }

    private void OnStageOutputClosed(object? sender, EventArgs e)
    {
        if (sender is not StageOutputWindow output || !ReferenceEquals(output, _stageOutput))
        {
            return;
        }

        output.Closed -= OnStageOutputClosed;
        _stageOutput = null;
        _stageOutputDeviceName = null;
        StageStatusText.Text = _stageCloseStatus;
        _stageCloseStatus = "Cerrada";
        UpdateOpenOutputsButton();
        NotifyMediaQueueOutputsChanged();
    }

    protected override void OnClosed(EventArgs e)
    {
        _songSearchTimer.Stop();
        _songSearchTimer.Tick -= OnSongSearchTimerTick;
        _mediaListTimer.Stop();
        _mediaListTimer.Tick -= OnMediaListTimerTick;
        _mirrorClockTimer.Stop();
        _mirrorClockTimer.Tick -= OnMirrorClockTimerTick;
        _session.PropertyChanged -= OnSessionPropertyChanged;
        ContentRendered -= OnContentRendered;
        _metrics.SnapshotUpdated -= OnMetricsUpdated;
        _metrics.Dispose();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        ClosePublicOutput("Cerrada");
        CloseStageOutput("Cerrada");
        base.OnClosed(e);
    }

    private sealed record SongCategoryGroup(string Label, IReadOnlyList<SongSummary> Songs);

    private sealed record PlaylistItemDisplay(PlaylistItemRecord Item, string Title);

    private sealed record MediaListItem(
        MediaRecord Record, string FileName, string StatusLabel, Visibility RetryVisibility, Visibility PlayVisibility);
}
