using System.Windows;
using EcomAssistant.Data.Models;
using EcomAssistant.Services;
using Microsoft.Extensions.DependencyInjection;

namespace EcomAssistant.Views;

public partial class StoreManageWindow : Window
{
    private readonly AuthService _auth;

    public StoreManageWindow()
    {
        InitializeComponent();
        _auth = App.Services.GetRequiredService<AuthService>();
        LoadStores();
    }

    private void LoadStores()
    {
        StoreGrid.ItemsSource = _auth.GetAllStores();
    }

    private void AddStore_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtNewName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请输入店铺名称", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var store = new Store
        {
            Name = name,
            TaobaoNick = TxtNewNick.Text.Trim(),
            Status = 1,
            SortOrder = 0
        };
        _auth.AddStore(store);
        _auth.BindUserToStore(_auth.CurrentUser!.Id, store.Id);

        TxtNewName.Text = string.Empty;
        TxtNewNick.Text = string.Empty;
        LoadStores();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => LoadStores();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
