using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using Dapper;
using EcomAssistant.Data;
using EcomAssistant.Services;
using EcomAssistant.Views;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace EcomAssistant;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    private const string ThemeSettingPath = "theme.setting";

    /// <summary>当前主题：true=Dark, false=Light</summary>
    public static bool IsDarkTheme { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        // 必须先加载主题，再让 base.OnStartup 触发 XAML 解析
        LoadTheme();

        base.OnStartup(e);

        // 让 Dapper 将下划线列名映射到 PascalCase 属性名
        DefaultTypeMap.MatchNamesWithUnderscores = true;

        // 让 Dapper 将下划线列名映射到 PascalCase 属性名
        DefaultTypeMap.MatchNamesWithUnderscores = true;

        // 创建日志查看器窗口（单例）
        var logViewer = Views.LogViewerWindow.GetInstance();
        
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30)
            .WriteTo.Sink(new Views.LogViewerSink(logViewer))
            .CreateLogger();

        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();

        try
        {
            var db = Services.GetRequiredService<Database>();
            db.Initialize();
            Log.Information("数据库初始化完成");
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "数据库初始化失败");
            MessageBox.Show($"数据库初始化失败: {ex.Message}", "启动错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        // 手动创建并显示登录窗口（确保在主题加载后）
        var loginWindow = new Views.LoginWindow();
        loginWindow.Show();
    }

    /// <summary>切换明/暗主题</summary>
    public static void ToggleTheme()
    {
        IsDarkTheme = !IsDarkTheme;
        ApplyTheme();
        SaveTheme();
    }

    /// <summary>应用当前主题</summary>
    private static void ApplyTheme()
    {
        var themePath = IsDarkTheme
            ? "Themes/DarkTheme.xaml"
            : "Themes/LightTheme.xaml";

        var rd = new ResourceDictionary
        {
            Source = new Uri(themePath, UriKind.Relative)
        };

        // 替换第一个 MergedDictionary（即主题色板）
        var appResources = Current.Resources;
        if (appResources.MergedDictionaries.Count > 0)
            appResources.MergedDictionaries[0] = rd;
        else
            appResources.MergedDictionaries.Add(rd);
    }

    /// <summary>从文件加载主题偏好</summary>
    private static void LoadTheme()
    {
        var path = GetThemeFilePath();
        try
        {
            if (File.Exists(path))
            {
                var content = File.ReadAllText(path).Trim().ToLower();
                IsDarkTheme = content == "dark";
            }
            else
            {
                IsDarkTheme = false; // 默认明色调
            }
        }
        catch
        {
            IsDarkTheme = false;
        }

        ApplyTheme();
        Log.Information("主题已加载: {Theme}", IsDarkTheme ? "暗色调" : "明色调");
    }

    /// <summary>保存主题偏好到文件</summary>
    private static void SaveTheme()
    {
        var path = GetThemeFilePath();
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(path, IsDarkTheme ? "dark" : "light");
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "保存主题偏好失败");
        }
    }

    private static string GetThemeFilePath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EcomAssistant", ThemeSettingPath);
    }

    private void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<Database>();
        services.AddSingleton<AuthService>();
        services.AddSingleton<LinkService>();
        services.AddSingleton<CategoryService>();
        services.AddSingleton<ExportService>();
        services.AddSingleton<ConfigService>();

        // Phase 2: RPA & 订单（所有操作使用实时 RPA，无需本地订单数据）
        services.AddSingleton<Rpa.RpaManager>();
        services.AddSingleton<FlagRpaService>();
        services.AddSingleton<LogisticsRpaService>();
        services.AddSingleton<RpaTimerService>();

        services.AddTransient<ViewModels.LoginViewModel>();
        services.AddSingleton<ViewModels.MainViewModel>();  // 主窗口 ViewModel 应为单例
        services.AddTransient<ViewModels.ProductViewModel>();
        services.AddTransient<ViewModels.CategoryViewModel>();
        services.AddTransient<ViewModels.ConfigViewModel>();
        services.AddTransient<ViewModels.AdminViewModel>();
        services.AddTransient<ViewModels.OrderViewModel>();

        services.AddSingleton<MainWindow>();  // 主窗口应为单例
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("应用退出");
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}

// ============================================================
// 转换器
// ============================================================

public class StoreStatusConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int i && i == 1 ? "启用" : "停用";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

public class StoreStatusBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int i && i == 1 ? "#EAF3DE" : "#FCEBEB";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

/// <summary>取反的 Bool→Visibility 转换器：true→Collapsed, false→Visible</summary>
public class InvertBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

/// <summary>类目缩进：ParentId > 0 时缩进 20px</summary>
public class CategoryIndentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int pid && pid > 0 ? new Thickness(20, 0, 0, 0) : new Thickness(0);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}

/// <summary>Null→Visibility 转换器：null/空→Collapsed，非空→Visible</summary>
public class NullToVisConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value == null || (value is string s && string.IsNullOrWhiteSpace(s))
            ? Visibility.Collapsed
            : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
