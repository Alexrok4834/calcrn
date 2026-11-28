using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using CalcRN.Core;
using Microsoft.Win32;

namespace CalcRN.App;

public partial class MainWindow
{
    private CalculationReport? PrepareReport()
    {
        var report = CalculationReport.Create(catalog!, Snapshot(), out var error);
        if (report is null)
            MessageBox.Show(this, $"Исправьте расчёт. {CalculationRow.ErrorText(error)}",
                "Неполный расчёт", MessageBoxButton.OK, MessageBoxImage.Information);
        return report;
    }

    private void ExportExcel(object sender, RoutedEventArgs e)
    {
        var report = PrepareReport();
        if (report is null) return;
        var dialog = new SaveFileDialog { Filter = "Книга Excel (*.xlsx)|*.xlsx", DefaultExt = ".xlsx",
            FileName = "Расчёт.xlsx", OverwritePrompt = true, Title = "Экспорт в Excel",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            ExcelReport.Save(dialog.FileName, report);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or InvalidDataException)
        {
            MessageBox.Show(this, "Не удалось записать книгу Excel. Проверьте доступ к файлу и допустимые для Excel размеры данных.",
                "Экспорт в Excel", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void PrintCalculation(object sender, RoutedEventArgs e)
    {
        var report = PrepareReport();
        if (report is null) return;
        try
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            var paginator = new PrintReport(report, new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
            dialog.PrintDocument(paginator, "Расчёт нагрузки");
        }
        catch (Exception ex) when (ex is PrintSystemException or PrintingCanceledException or IOException or
            UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, "Не удалось напечатать расчёт. Проверьте выбранный принтер и параметры страницы.",
                "Печать", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
