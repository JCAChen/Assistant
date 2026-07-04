using System.Windows;
using System.Windows.Controls;

namespace EcomAssistant.Views;

public partial class ProductPanel : UserControl
{
    public ProductPanel()
    {
        InitializeComponent();
    }

    private void CheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.ProductViewModel vm)
        {
            vm.RefreshSelectedLinks();
        }
    }
}
