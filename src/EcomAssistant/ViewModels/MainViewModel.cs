using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using EcomAssistant.Data.Models;
using EcomAssistant.Services;

namespace EcomAssistant.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly AuthService _auth;
    private readonly ProductViewModel _productVm;
    private readonly CategoryViewModel _categoryVm;
    private readonly OrderViewModel _orderVm;
    private readonly ConfigViewModel _configVm;
    private readonly AdminViewModel _adminVm;

    private ObservableCollection<Store> _stores = new();
    private Store? _selectedStore;
    private string _currentUser = string.Empty;
    private int _selectedTab;

    public ObservableCollection<Store> Stores { get => _stores; set => SetProperty(ref _stores, value); }
    public Store? SelectedStore
    {
        get => _selectedStore;
        set
        {
            if (SetProperty(ref _selectedStore, value) && value != null)
        {
            _auth.SwitchStore(value);
            _productVm.StoreId = value.Id;
            _categoryVm.StoreId = value.Id;
            _orderVm.StoreId = value.Id;
            _configVm.StoreId = value.Id;
            _adminVm.StoreId = value.Id;
            _productVm.LoadImportCategories();
            _productVm.LoadLinks();
            _categoryVm.LoadCategories();
        }
        }
    }
    public string CurrentUser { get => _currentUser; set => SetProperty(ref _currentUser, value); }
    public int SelectedTab { get => _selectedTab; set => SetProperty(ref _selectedTab, value); }

    public ProductViewModel ProductVm => _productVm;
    public CategoryViewModel CategoryVm => _categoryVm;
    public OrderViewModel OrderVm => _orderVm;
    public ConfigViewModel ConfigVm => _configVm;
    public AdminViewModel AdminVm => _adminVm;

    /// <summary>是否为系统管理员</summary>
    public bool IsAdmin => _auth.CurrentUser?.Role == "admin";

    /// <summary>是否为运营人员（非管理员）</summary>
    public bool IsOperator => _auth.CurrentUser?.Role != "admin";

    public ICommand LogoutCommand { get; }
    public ICommand ManageStoresCommand { get; }

    public MainViewModel(AuthService auth, ProductViewModel productVm,
        CategoryViewModel categoryVm, OrderViewModel orderVm,
        ConfigViewModel configVm, AdminViewModel adminVm)
    {
        _auth = auth;
        _productVm = productVm;
        _categoryVm = categoryVm;
        _orderVm = orderVm;
        _configVm = configVm;
        _adminVm = adminVm;

        CurrentUser = auth.CurrentUser?.Username ?? "";
        _productVm.StoreId = auth.CurrentStore?.Id ?? 0;
        _adminVm.StoreId = auth.CurrentStore?.Id ?? 0;

        LogoutCommand = new RelayCommand(ExecuteLogout);
        ManageStoresCommand = new RelayCommand(ExecuteManageStores);

        LoadStores();
    }

    private void LoadStores()
    {
        var stores = _auth.GetUserStores();
        Stores = new ObservableCollection<Store>(stores);
        if (stores.Count > 0)
            SelectedStore = stores[0];
    }

    private void ExecuteLogout(object? _)
    {
        var loginWin = new Views.LoginWindow();
        loginWin.Show();
        Application.Current.Windows.OfType<Views.MainWindow>().FirstOrDefault()?.Close();
    }

    private void ExecuteManageStores(object? _)
    {
        var dialog = new Views.StoreManageWindow();
        dialog.Owner = Application.Current.Windows.OfType<Views.MainWindow>().FirstOrDefault();
        if (dialog.ShowDialog() == true)
        {
            LoadStores();
        }
    }
}
