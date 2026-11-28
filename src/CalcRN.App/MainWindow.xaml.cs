using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using CalcRN.Core;

namespace CalcRN.App;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<CalculationRow> rows = [];
    private WorkCatalog? catalog;

    public MainWindow()
    {
        InitializeComponent();
        Entries.ItemsSource = rows;
        try
        {
            using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "catalog.json"));
            catalog = WorkCatalog.Load(stream);
            Reference.ItemsSource = Search("", false);
            InsertBlankRow();
            savedRows = Snapshot();
            ContentRendered += OfferRecovery;
            Closing += SaveOnClosing;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            CatalogError.Text = "Справочник нормативов не загружен. Проверьте файл catalog.json в папке приложения.";
            CatalogError.Visibility = Visibility.Visible;
            FileActions.IsEnabled = Actions.IsEnabled = Entries.IsEnabled = Filter.IsEnabled = false;
            Total.Text = "Недоступно";
        }
    }

    internal IReadOnlyList<CatalogDisplay> Search(string query, bool onlySelectable) =>
        catalog?.Search(query, onlySelectable).Select(item => new CatalogDisplay(item)).ToArray() ?? [];

    private void FilterChanged(object sender, TextChangedEventArgs e) =>
        Reference.ItemsSource = Search(Filter.Text, false);

    private void Recalculate()
    {
        if (catalog is null) return;
        var entries = rows.Select(row => new WorkEntry(
            row.Selected?.Item.Id, row.Quantity, row.Selected is null && !string.IsNullOrWhiteSpace(row.Query)));
        var result = WorkloadCalculator.Calculate(entries, catalog.SelectableRates);
        for (int i = 0; i < rows.Count; i++) rows[i].SetResult(result.Entries[i]);
        Total.Text = result.TotalMinutes?.FormatHours() ?? $"Неполный расчёт. {CalculationRow.ErrorText(result.TotalError)}";
    }

    private void InsertBlankRow()
    {
        var row = new CalculationRow(Recalculate);
        rows.Add(row);
        Entries.SelectedItem = row;
        Entries.ScrollIntoView(row);
        Recalculate();
    }

    private void AddRow(object sender, RoutedEventArgs e) => InsertBlankRow();

    private void ActivateRow(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(Entries, source) is DataGridRow { Item: CalculationRow row })
            Entries.SelectedItem = row;
    }

    private void SelectedRowChanged(object sender, SelectionChangedEventArgs e) =>
        DeleteButton.IsEnabled = Entries.SelectedItem is CalculationRow;

    private void DeleteRow(object sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is CalculationRow row) rows.Remove(row);
        if (rows.Count == 0) InsertBlankRow();
        else Recalculate();
    }

    private void ClearRows(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Очистить все строки расчёта?", "Очистка расчёта",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        rows.Clear();
        InsertBlankRow();
    }
}
