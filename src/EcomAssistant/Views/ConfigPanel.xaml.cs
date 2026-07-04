using System.Windows;
using System.Windows.Controls;
using EcomAssistant.ViewModels;

namespace EcomAssistant.Views;

public partial class ConfigPanel : UserControl
{
    public ConfigPanel()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ConfigViewModel vm)
        {
            vm.PropertyChanged += (s, args) =>
            {
                if (args.PropertyName == nameof(ConfigViewModel.SelectedCategory))
                {
                    SectionTitle.Text = $"配置: {vm.SelectedCategory}";
                }
            };
        }
    }

    private void CategoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string cat && DataContext is ConfigViewModel vm)
        {
            vm.SelectCategoryCommand.Execute(cat);
        }
    }
}
