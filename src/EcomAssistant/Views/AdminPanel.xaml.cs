using System.Windows;
using System.Windows.Controls;
using EcomAssistant.ViewModels;

namespace EcomAssistant.Views;

public partial class AdminPanel : UserControl
{
    public AdminPanel()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AdminViewModel vm)
            vm.SetPasswordGetter(() => PwdNewUser?.Password ?? string.Empty);
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is AdminViewModel vm)
            vm.RpaLog = string.Empty;
    }
}
