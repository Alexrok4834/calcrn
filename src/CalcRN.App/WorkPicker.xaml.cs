using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CalcRN.App;

public partial class WorkPicker : UserControl
{
    private bool updating;
    private CatalogDisplay? original;
    private Core.RateChoice originalChoice;
    private string originalHours = "";
    private string originalQuery = "";

    public WorkPicker() => InitializeComponent();

    private void RowChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Choices.IsOpen = false;
        SetText((e.NewValue as CalculationRow)?.Query ?? "");
    }

    private void SetText(string text)
    {
        updating = true;
        Editor.Text = text;
        Editor.CaretIndex = text.Length;
        updating = false;
    }

    private void BeginEdit(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is not CalculationRow row) return;
        original = row.Selected;
        originalQuery = row.Query;
        originalChoice = row.Choice;
        originalHours = row.CustomHours;
    }

    private void ShowChoices(string query)
    {
        if (Window.GetWindow(this) is not MainWindow window) return;
        Options.ItemsSource = window.Search(query, true);
        Options.SelectedIndex = -1;
        Choices.IsOpen = Options.Items.Count > 0;
    }

    private void ToggleChoices(object sender, RoutedEventArgs e)
    {
        Editor.Focus();
        if (Choices.IsOpen) Choices.IsOpen = false;
        else ShowChoices("");
    }

    private void QueryChanged(object sender, TextChangedEventArgs e)
    {
        if (updating || DataContext is not CalculationRow row) return;
        row.Edit(Editor.Text, null);
        ShowChoices(Editor.Text);
    }

    private void Confirm(CatalogDisplay item)
    {
        if (DataContext is not CalculationRow row) return;
        row.Edit(item.Item.DisplayName, item);
        SetText(row.Query);
        original = item;
        originalQuery = row.Query;
        originalChoice = row.Choice;
        originalHours = row.CustomHours;
        Choices.IsOpen = false;
    }

    private void ChooseWithMouse(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(Options, source) is ListBoxItem { Content: CatalogDisplay item })
        {
            Confirm(item);
            Editor.Focus();
            e.Handled = true;
        }
    }

    private void HandleKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Down or Key.Up)
        {
            if (!Choices.IsOpen) ShowChoices(Editor.Text);
            if (Options.Items.Count > 0)
            {
                int offset = e.Key == Key.Down ? 1 : -1;
                Options.SelectedIndex = Math.Clamp(Options.SelectedIndex + offset, 0, Options.Items.Count - 1);
                Options.ScrollIntoView(Options.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && DataContext is CalculationRow row)
        {
            row.Edit(originalQuery, original, originalChoice, originalHours);
            SetText(originalQuery);
            Choices.IsOpen = false;
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Tab)
        {
            if (Choices.IsOpen && Options.SelectedItem is CatalogDisplay item) Confirm(item);
            Choices.IsOpen = false;
            e.Handled = e.Key == Key.Enter;
        }
    }
}
