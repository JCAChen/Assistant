using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;
using Serilog;

namespace EcomAssistant.Rpa;

/// <summary>
/// RPA 基类：提供通用等待、重试、截图等能力
/// 支持共享 WebDriver（所有平台共用同一浏览器窗口）
/// </summary>
public abstract class RpaBase
{
    protected readonly ILogger _logger;
    protected RpaConfig Config { get; private set; } = new();
    protected IWebDriver? _driver;
    protected WebDriverWait? _wait;

    /// <summary>当前引擎专属的标签页句柄（用于复用标签页）</summary>
    protected string? _myTabHandle;
    /// <summary>是否首次导航（首次直接使用当前标签页）</summary>
    private bool _firstNavigation = true;

    protected RpaBase()
    {
        _logger = Log.ForContext(GetType());
    }

    /// <summary>是否已初始化</summary>
    public bool IsInitialized { get; protected set; }

    /// <summary>设置共享的 WebDriver（由 RpaManager 统一创建）</summary>
    public void SetSharedDriver(IWebDriver driver)
    {
        _driver = driver;
    }

    /// <summary>初始化</summary>
    public virtual Task InitAsync(RpaConfig config)
    {
        Config = config;
        IsInitialized = true;
        _wait = _driver != null
            ? new WebDriverWait(_driver, TimeSpan.FromSeconds(config.TimeoutSeconds))
            : null;
        _firstNavigation = true;
        _myTabHandle = null;
        _logger.Information("[{Type}] RPA 已初始化: BrowserMode={Mode}, UseMock={Mock}",
            GetType().Name, config.BrowserMode, config.UseMock);
        return Task.CompletedTask;
    }

    /// <summary>确保已登录</summary>
    public abstract Task EnsureLoginAsync();

    /// <summary>释放资源（不关闭共享驱动）</summary>
    public abstract void Dispose();

    /// <summary>
    /// 导航到指定 URL：首次使用当前标签页，后续复用已分配的标签页。
    /// 快递助手始终使用第一个标签页（tab 0），拼多多/淘宝各自有一个专属标签页。
    /// </summary>
    protected void NavigateToUrl(string url)
    {
        if (_driver == null) throw new InvalidOperationException("共享驱动未设置");

        try
        {
            if (_myTabHandle != null)
            {
                // 已有专属标签页 → 检查是否还存在，存在则切换并导航
                var handles = _driver.WindowHandles;
                if (handles.Contains(_myTabHandle))
                {
                    _driver.SwitchTo().Window(_myTabHandle);
                    _driver.Navigate().GoToUrl(url);
                    return;
                }
                // 标签页已关闭 → 重新创建
                _logger.Information("[{Type}] 标签页已关闭，重新创建...", GetType().Name);
            }

            if (!_firstNavigation)
            {
                // 非首次 → 打开新标签页
                ((IJavaScriptExecutor)_driver).ExecuteScript("window.open();");
                var handles = _driver.WindowHandles;
                _myTabHandle = handles[handles.Count - 1];
                _driver.SwitchTo().Window(_myTabHandle);
            }
            else
            {
                // 首次 → 使用当前标签页，记录句柄
                _myTabHandle = _driver.CurrentWindowHandle;
                _firstNavigation = false;
            }

            _driver.Navigate().GoToUrl(url);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "[{Type}] 导航失败，尝试在当前标签页导航", GetType().Name);
            try { _driver.Navigate().GoToUrl(url); } catch { }
        }
    }

    /// <summary>切换到当前引擎的标签页</summary>
    protected void SwitchToMyTab()
    {
        if (_driver == null || _myTabHandle == null) return;

        try
        {
            if (_driver.WindowHandles.Contains(_myTabHandle))
                _driver.SwitchTo().Window(_myTabHandle);
        }
        catch { }
    }

    /// <summary>
    /// 仅打开标签页并导航到 URL（不检查登录状态）。
    /// 用于初始化阶段同时打开所有平台的标签页。
    /// </summary>
    /// <param name="url">目标 URL</param>
    /// <param name="forceNewTab">强制创建新标签页（用于第 2、3 个平台，避免复用当前标签页）</param>
    public void NavigateToPlatformTab(string url, bool forceNewTab = false)
    {
        if (forceNewTab && _driver != null)
        {
            // 强制创建独立标签页，不依赖 _firstNavigation 逻辑
            ((IJavaScriptExecutor)_driver).ExecuteScript("window.open();");
            var handles = _driver.WindowHandles;
            _myTabHandle = handles[handles.Count - 1];
            _driver.SwitchTo().Window(_myTabHandle);
            _firstNavigation = false; // 标记为非首次，后续 NavigateToUrl 会复用此标签页
            _driver.Navigate().GoToUrl(url);
            _logger.Information("[{Type}] 📑 已创建独立标签页: {Handle}, URL={Url}",
                GetType().Name, _myTabHandle[..Math.Min(8, _myTabHandle.Length)], url);
        }
        else
        {
            NavigateToUrl(url);
        }
    }

    /// <summary>通用重试（带返回值）</summary>
    protected async Task<T?> RetryAsync<T>(Func<Task<T>> action, string operationName)
    {
        for (int i = 0; i < Config.MaxRetries; i++)
        {
            try
            {
                return await action();
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "[{Type}] {Op} 第 {Attempt}/{Max} 次失败",
                    GetType().Name, operationName, i + 1, Config.MaxRetries);
                if (i < Config.MaxRetries - 1)
                    await Task.Delay(1000 * (i + 1)); // 递增退避
            }
        }
        _logger.Error("[{Type}] {Op} 全部重试失败", GetType().Name, operationName);
        return default;
    }

    /// <summary>通用重试（无返回值）</summary>
    protected async Task<bool> RetryAsync(Func<Task> action, string? operationName = null)
    {
        for (int i = 0; i < Config.MaxRetries; i++)
        {
            try
            {
                await action();
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "[{Type}] {Op} 第 {Attempt}/{Max} 次失败",
                    GetType().Name, operationName ?? "操作", i + 1, Config.MaxRetries);
                if (i < Config.MaxRetries - 1)
                    await Task.Delay(1000 * (i + 1));
            }
        }
        _logger.Error("[{Type}] {Op} 全部重试失败", GetType().Name, operationName ?? "操作");
        return false;
    }

    /// <summary>模拟操作延迟</summary>
    protected async Task SimulateDelay()
    {
        await Task.Delay(Config.OperationDelaySec * 1000);
    }
}
