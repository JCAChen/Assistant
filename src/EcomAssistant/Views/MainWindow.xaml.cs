using System.Windows;
using System.Windows.Media;
using EcomAssistant.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EcomAssistant.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = App.Services.GetRequiredService<MainViewModel>();

        // 根据当前主题设置图标文字
        UpdateThemeIcon();
    }

    private void ToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        App.ToggleTheme();
        UpdateThemeIcon();
    }

    private void UpdateThemeIcon()
    {
        BtnTheme.Content = App.IsDarkTheme ? "☀" : "☾";
    }
}
