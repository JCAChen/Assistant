using System.Windows;
using System.Windows.Controls;
using EcomAssistant.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EcomAssistant.Views;

public partial class LoginWindow : Window
{
    private LoginViewModel _vm = null!;

    public LoginWindow()
    {
        InitializeComponent();
        _vm = App.Services.GetRequiredService<LoginViewModel>();
        DataContext = _vm;

        // 设置登录成功回调
        _vm.OnLoginSuccess = () =>
        {
            // 在 UI 线程上执行
            Dispatcher.Invoke(() =>
            {
                var mainWin = App.Services.GetRequiredService<MainWindow>();
                mainWin.Show();
                Application.Current.MainWindow = mainWin;
                this.Close();
            });
        };

        // 当用户名变化时，自动填充已保存的密码
        _vm.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(LoginViewModel.Username) && !string.IsNullOrEmpty(_vm.Username))
            {
                var savedPwd = _vm.GetSavedPasswordFor(_vm.Username);
                if (savedPwd != null)
                {
                    TxtPassword.Password = savedPwd;
                    ChkRememberMe.IsChecked = true;
                }
            }
        };

        Loaded += (s, e) =>
        {
            // 如果有默认用户名，填密码并聚焦密码框；否则聚焦下拉框
            if (!string.IsNullOrEmpty(_vm.Username))
            {
                var savedPwd = _vm.GetSavedPasswordFor(_vm.Username);
                if (savedPwd != null)
                    TxtPassword.Password = savedPwd;
                TxtPassword.Focus();
            }
            else
            {
                CmbUsername.Focus();
            }
        };

        // 处理窗口关闭事件（用户点击右上角关闭按钮）
        Closing += (s, e) =>
        {
            // 如果主窗口还没有打开，则退出应用
            if (Application.Current.MainWindow == this)
            {
                Application.Current.Shutdown();
            }
        };
    }
}
