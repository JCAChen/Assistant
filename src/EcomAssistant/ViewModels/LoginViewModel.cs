using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using EcomAssistant.Common;
using EcomAssistant.Services;

namespace EcomAssistant.ViewModels;

public class LoginViewModel : ViewModelBase
{
    private readonly AuthService _auth;
    private string _username = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _rememberMe;

    public string Username { get => _username; set => SetProperty(ref _username, value); }
    public string ErrorMessage { get => _errorMessage; set => SetProperty(ref _errorMessage, value); }

    public bool RememberMe
    {
        get => _rememberMe;
        set => SetProperty(ref _rememberMe, value);
    }

    /// <summary>已保存的账号列表（仅用户名，用于下拉框）</summary>
    public ObservableCollection<string> SavedAccounts { get; } = new();

    /// <summary>是否有保存的账号</summary>
    public bool HasSavedAccounts => SavedAccounts.Count > 0;

    public ICommand LoginCommand { get; }
    public ICommand CancelCommand { get; }

    /// <summary>登录成功回调（由 View 设置）</summary>
    public Action? OnLoginSuccess { get; set; }

    public LoginViewModel(AuthService auth)
    {
        _auth = auth;
        LoginCommand = new RelayCommand(ExecuteLogin);
        CancelCommand = new RelayCommand(() => 
        {
            // 安全退出：关闭所有窗口
            var app = Application.Current;
            if (app.MainWindow != null)
            {
                app.MainWindow.Close();
            }
            app.Shutdown();
        });
        LoadSavedAccounts();
    }

    private void LoadSavedAccounts()
    {
        var accounts = CredentialStore.GetAccounts();
        foreach (var (username, _) in accounts)
            SavedAccounts.Add(username);

        // 自动选中上次登录的账号
        var last = CredentialStore.GetLastUsername();
        if (!string.IsNullOrEmpty(last) && SavedAccounts.Contains(last))
        {
            Username = last;
            RememberMe = true;
        }
    }

    /// <summary>根据当前选中的用户名获取已保存的密码（如果有）</summary>
    public string? GetSavedPasswordFor(string username)
    {
        var accounts = CredentialStore.GetAccounts();
        var match = accounts.FirstOrDefault(a => a.Username == username);
        return match.Username == username ? match.Password : null;
    }

    private void ExecuteLogin(object? parameter)
    {
        if (parameter is not System.Windows.Controls.PasswordBox passwordBox)
        {
            ErrorMessage = "内部错误";
            return;
        }

        ErrorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(Username))
        {
            ErrorMessage = "请输入用户名";
            return;
        }

        if (_auth.Login(Username, passwordBox.Password))
        {
            // 保存账号（密码仅当勾选"记住密码"时保存）
            CredentialStore.SaveAccount(Username, RememberMe ? passwordBox.Password : null);

            // 通过回调通知 View 登录成功
            OnLoginSuccess?.Invoke();
        }
        else
        {
            ErrorMessage = "用户名或密码错误";
        }
    }
}
