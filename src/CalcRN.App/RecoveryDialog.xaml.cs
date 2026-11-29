using System.Windows;

namespace CalcRN.App;

public partial class RecoveryDialog : Window
{
    public RecoveryDialog() => InitializeComponent();

    private void Restore(object sender, RoutedEventArgs e) => DialogResult = true;
}
