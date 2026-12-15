using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using CalcRN.Core;
using Microsoft.Win32;

namespace CalcRN.App;

public partial class MainWindow
{
    private const string CalculationFilter = "Расчёты CalcRN (*.calcrn)|*.calcrn";
    private DraftRow[] savedRows = [];
    private string? currentPath;

    private static string RecoveryPath => Path.Combine(
        Environment.GetEnvironmentVariable("LOCALAPPDATA") ??
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CalcRN", "last-calculation.json");

    private DraftRow[] Snapshot() => rows.Select(row =>
        new DraftRow(row.Selected?.Item.Id, row.Query, row.Quantity) { Choice = row.Choice, CustomHours = row.CustomHours }).ToArray();

    private bool CanReplace() => savedRows.SequenceEqual(Snapshot()) ||
        MessageBox.Show(this, "Продолжить без сохранения изменений в текущем расчёте?", "Несохранённые изменения",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void NewCalculation(object sender, RoutedEventArgs e)
    {
        if (!CanReplace()) return;
        rows.Clear();
        InsertBlankRow();
        currentPath = null;
        savedRows = Snapshot();
    }

    private void SaveCalculation(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = CalculationFilter, AddExtension = true, DefaultExt = ".calcrn",
            OverwritePrompt = true, Title = "Сохранить расчёт",
            InitialDirectory = Path.GetDirectoryName(currentPath) ??
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            FileName = currentPath?.EndsWith(".calcrn.json", StringComparison.OrdinalIgnoreCase) == true
                ? Path.GetFileNameWithoutExtension(currentPath)
                : Path.GetFileName(currentPath) ?? "Расчёт.calcrn"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var snapshot = Snapshot();
            CalculationFile.Write(dialog.FileName, catalog!, snapshot, overwrite: true);
            currentPath = dialog.FileName;
            savedRows = snapshot;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            MessageBox.Show(this, "Не удалось сохранить расчёт. Проверьте путь и права на запись.",
                "Сохранение расчёта", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenCalculation(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Расчёты CalcRN (*.calcrn, *.calcrn.json)|*.calcrn;*.calcrn.json", Title = "Открыть расчёт",
            InitialDirectory = Path.GetDirectoryName(currentPath) ??
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(this) == true) LoadCalculation(dialog.FileName, recovery: false);
    }

    private void LoadCalculation(string path, bool recovery)
    {
        try
        {
            var document = CalculationFile.Read(path, catalog!);
            if (recovery)
            {
                if (!document.Any(row => row.ItemId is not null || !string.IsNullOrWhiteSpace(row.Query)
                    || !string.IsNullOrWhiteSpace(row.Quantity))) return;
                var prompt = new RecoveryDialog { Owner = this };
                if (prompt.ShowDialog() != true) return;
            }
            var replacement = document.Select(draft =>
            {
                var item = draft.ItemId is null ? null : new CatalogDisplay(catalog!.Find(draft.ItemId)!);
                return new CalculationRow(Recalculate, item, item?.Item.DisplayName ?? draft.Query, draft.Quantity, draft.Choice, draft.CustomHours);
            }).ToArray();
            if (!recovery && !CanReplace()) return;
            rows.Clear();
            foreach (var row in replacement) rows.Add(row);
            if (rows.Count == 0) InsertBlankRow();
            else
            {
                Entries.SelectedItem = rows[0];
                Recalculate();
            }
            currentPath = recovery ? null : path;
            if (!recovery) savedRows = Snapshot();
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            var message = ex is CatalogMismatchException
                ? "Для этого расчёта требуется другая версия справочника или файл справочника с другой контрольной суммой."
                : "Не удалось открыть расчёт. Проверьте формат файла, доступ к нему и наличие выбранных работ в справочнике.";
            MessageBox.Show(this, message, "Открытие расчёта", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OfferRecovery(object? sender, EventArgs e)
    {
        ContentRendered -= OfferRecovery;
        if (File.Exists(RecoveryPath))
            LoadCalculation(RecoveryPath, recovery: true);
    }

    private void SaveOnClosing(object? sender, CancelEventArgs e)
    {
        if (e.Cancel) return;
        while (true)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RecoveryPath)!);
                CalculationFile.Write(RecoveryPath, catalog!, Snapshot(), overwrite: true);
                return;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                var choice = MessageBox.Show(this,
                    "Не удалось сохранить последний расчёт. Повторить запись? Выберите «Нет», чтобы закрыть без автосохранения, или «Отмена», чтобы вернуться к расчёту.",
                    "Автосохранение", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
                if (choice == MessageBoxResult.Yes) continue;
                e.Cancel = choice != MessageBoxResult.No;
                return;
            }
        }
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException;
}
