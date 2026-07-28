using System.Windows;
using Renuevo.Presenter.Import.FreeShow;

namespace Renuevo.Presenter;

public partial class FreeShowImportPreviewWindow : Window
{
    private readonly IReadOnlyList<FreeShowPreviewRow> _rows;

    public FreeShowImportPreviewWindow(IReadOnlyList<FreeShowPreviewRow> rows)
    {
        InitializeComponent();
        _rows = rows;
        RowsListBox.ItemsSource = rows;
    }

    public IReadOnlyList<FreeShowPreviewRow> SelectedRows =>
        _rows.Where(row => row.IsSelected).ToList();

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
