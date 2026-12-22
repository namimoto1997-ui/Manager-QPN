using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using QpnManager.Application.Import;
using QpnManager.Infrastructure.Import;

namespace QpnManager.Presentation.Wpf;

public partial class ImportDialog : Window
{
    private readonly string _filePath;
    private readonly ExcelCodeSourceReader _reader = new();
    private IReadOnlyList<SheetPreview> _sheets = [];

    public ImportDialog(string filePath)
    {
        _filePath = filePath;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public CodeSourceOptions? SelectedOptions
    {
        get
        {
            if (SheetCombo.SelectedItem is not string sheetName || ColumnCombo.SelectedIndex < 0)
            {
                return null;
            }

            return new CodeSourceOptions(SheetName: sheetName, ColumnIndex: ColumnCombo.SelectedIndex);
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _sheets = await Task.Run(async () =>
            {
                await using var stream = new FileStream(
                    _filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                return await _reader.ListSheetsAsync(stream, previewRowCount: 8);
            });
            SheetCombo.ItemsSource = _sheets.Select(s => s.Name).ToList();
            if (_sheets.Count == 0)
            {
                SheetInfoText.Text = "File không có sheet nào.";
                return;
            }

            SheetCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không đọc được file Excel: {ex.Message}", "Nhập QPN",
                MessageBoxButton.OK, MessageBoxImage.Error);
            DialogResult = false;
        }
    }

    private void OnSheetChanged(object sender, SelectionChangedEventArgs e)
    {
        var sheet = _sheets.ElementAtOrDefault(SheetCombo.SelectedIndex);
        if (sheet is null)
        {
            PreviewGrid.ItemsSource = null;
            ColumnCombo.ItemsSource = null;
            SheetInfoText.Text = string.Empty;
            return;
        }

        var table = new DataTable();
        for (var index = 0; index < sheet.ColumnCount; index++)
        {
            table.Columns.Add(ColumnLetter(index));
        }

        foreach (var row in sheet.PreviewRows)
        {
            table.Rows.Add(row.Cast<object?>().Select(value => value ?? DBNull.Value).ToArray());
        }

        PreviewGrid.ItemsSource = table.DefaultView;
        ColumnCombo.ItemsSource = Enumerable.Range(0, sheet.ColumnCount).Select(ColumnLetter).ToList();
        ColumnCombo.SelectedIndex = sheet.ColumnCount > 0 ? 0 : -1;
        SheetInfoText.Text = $"{sheet.Name}: {sheet.RowCount} dòng, {sheet.ColumnCount} cột";
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (SelectedOptions is null)
        {
            MessageBox.Show(this, "Chọn sheet và cột cần nhập.", "Nhập QPN",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private static string ColumnLetter(int index)
    {
        var value = index + 1;
        var name = string.Empty;
        while (value > 0)
        {
            value--;
            name = (char)('A' + (value % 26)) + name;
            value /= 26;
        }

        return name;
    }
}
