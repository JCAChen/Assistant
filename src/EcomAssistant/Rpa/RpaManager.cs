using Dapper;
using EcomAssistant.Services;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using Serilog;

namespace EcomAssistant.Rpa;

/// <summary>
/// RPA 管理器：管理快递助手 + 双采购平台（拼多多/淘宝）RPA 实例
/// 所有平台共用同一浏览器窗口（标签页切换）
/// </summary>
public class RpaManager : IDisposable
{
    private readonly ConfigService _configService;
    private readonly ILogger _logger;

    private IKuaidiHelperRpa? _kuaidiRpa;
    private IPinduoduoRpa? _pddRpa;
    private ITaobaoRpa? _taobaoRpa;
    private RpaConfig? _config;
    private IWebDriver? _sharedDriver;
    private bool _ownsDriver;

    private readonly object _lock = new();

    /// <summary>快递助手 RPA</summary>
    public IKuaidiHelperRpa? KuaidiRpa => _kuaidiRpa;

    /// <summary>拼多多采购 RPA（兼容旧接口）</summary>
    public IPinduoduoRpa? PddRpa => _pddRpa;

    /// <summary>淘宝采购 RPA</summary>
    public ITaobaoRpa? TaobaoRpa => _taobaoRpa;

    /// <summary>RPA 是否已初始化（快递助手必须成功，采购平台可选）</summary>
    public bool IsInitialized => _kuaidiRpa?.IsInitialized == true;

    /// <summary>当前 RPA 配置</summary>
    public RpaConfig? CurrentConfig => _config;

    /// <summary>RPA 状态变更事件</summary>
    public event Action<string>? StatusChanged;

    public RpaManager(ConfigService configService)
    {
        _configService = configService;
        _logger = Log.ForContext<RpaManager>();
    }

    /// <summary>
    /// 根据平台获取对应的采购 RPA 实例
    /// </summary>
    public IPurchaseRpa? GetPurchaseRpa(string platform)
    {
        return platform switch
        {
            "pinduoduo" => _pddRpa,
            "taobao" => _taobaoRpa,
            _ => null
        };
    }

    /// <summary>从 system_config 加载配置并初始化 RPA 引擎</summary>
    public async Task InitializeAsync()
    {
        lock (_lock)
        {
            if (IsInitialized) return;
        }

        _config = LoadConfig();

        if (_config.UseMock)
        {
            _kuaidiRpa = new MockKuaidiHelperRpa();
            // 拼多多和淘宝暂时禁用（使用 Mock 对象但不初始化浏览器）
            _pddRpa = new MockPinduoduoRpa();
            _taobaoRpa = new MockTaobaoRpa();
        }
        else
        {
            // 创建共享 ChromeDriver（所有平台共用一个浏览器窗口）
            _sharedDriver = CreateSharedDriver(_config);
            _ownsDriver = true;

            _kuaidiRpa = new KuaidiHelperRpa();
            _pddRpa = new PinduoduoRpa();
            _taobaoRpa = new TaobaoRpa();

            // 传递共享驱动
            if (_kuaidiRpa is RpaBase kuaidiBase) kuaidiBase.SetSharedDriver(_sharedDriver);
            if (_pddRpa is RpaBase pddBase) pddBase.SetSharedDriver(_sharedDriver);
            if (_taobaoRpa is RpaBase taobaoBase) taobaoBase.SetSharedDriver(_sharedDriver);
        }

        // 初始化快递助手（主要工作台）
        await _kuaidiRpa.InitAsync(_config);
        
        // 初始化采购平台（拼多多和淘宝）
        if (_pddRpa != null)
        {
            try { await _pddRpa.InitAsync(_config); _logger.Information("[RpaManager] ✅ 拼多多 RPA 初始化完成"); }
            catch (Exception ex) { _logger.Warning(ex, "[RpaManager] 拼多多 RPA 初始化失败（非致命）"); }
        }
        if (_taobaoRpa != null)
        {
            try { await _taobaoRpa.InitAsync(_config); _logger.Information("[RpaManager] ✅ 淘宝 RPA 初始化完成"); }
            catch (Exception ex) { _logger.Warning(ex, "[RpaManager] 淘宝 RPA 初始化失败（非致命）"); }
        }

        lock (_lock)
        {
            StatusChanged?.Invoke("RPA 就绪");
            _logger.Information("[RpaManager] RPA 引擎初始化完成: Mode={Mode}, 快递助手+双平台",
                _config.UseMock ? "Mock" : "Selenium");
        }
    }

    /// <summary>重新加载配置并重建 RPA 实例</summary>
    public async Task ReinitializeAsync()
    {
        await ShutdownAsync();
        await InitializeAsync();
    }

    /// <summary>确保所有 RPA 都已登录（快递助手 + 采购平台）</summary>
    public async Task EnsureAllLoginAsync()
    {
        if (!IsInitialized) await InitializeAsync();

        try
        {
            // ── Phase 1: 同时打开三个标签页（不等待登录） ──
            // 策略：第一个平台使用当前标签页（ChromeDriver 启动时的空白页），
            // 其余平台强制用 window.open() 创建独立标签页，避免覆盖。
            _logger.Information("[RpaManager] 📑 同时打开三个标签页...");
            var config = _config ?? LoadConfig();

            // Tab 0: 快递助手（使用当前标签页，forceNewTab=false）
            try
            {
                if (_kuaidiRpa is RpaBase kuaidiBase) kuaidiBase.NavigateToPlatformTab(config.KuaidiHomeUrl);
                _logger.Information("[RpaManager] 📑 快递助手标签页已打开");
            }
            catch (Exception ex) { _logger.Warning(ex, "[RpaManager] 快递助手标签页打开失败"); }

            // Tab 1: 拼多多（强制创建新标签页）
            try
            {
                if (_pddRpa is RpaBase pddBase) pddBase.NavigateToPlatformTab(config.PddOrdersUrl, forceNewTab: true);
                _logger.Information("[RpaManager] 📑 拼多多标签页已打开");
            }
            catch (Exception ex) { _logger.Warning(ex, "[RpaManager] 拼多多标签页打开失败"); }

            // Tab 2: 淘宝（强制创建新标签页）
            try
            {
                if (_taobaoRpa is RpaBase taobaoBase) taobaoBase.NavigateToPlatformTab(config.TaobaoOrdersUrl, forceNewTab: true);
                _logger.Information("[RpaManager] 📑 淘宝标签页已打开");
            }
            catch (Exception ex) { _logger.Warning(ex, "[RpaManager] 淘宝标签页打开失败"); }

            // ── Phase 2: 等待用户在三个标签页中手动登录 ──
            _logger.Information("[RpaManager] 🔐 等待用户在三个标签页中登录...");
            await _kuaidiRpa!.EnsureLoginAsync();
            _logger.Information("[RpaManager] ✅ 快递助手登录成功");
            
            if (_pddRpa?.IsInitialized == true)
            {
                try { await _pddRpa.EnsureLoginAsync(); _logger.Information("[RpaManager] ✅ 拼多多登录成功"); }
                catch (Exception ex) { _logger.Warning(ex, "[RpaManager] 拼多多登录失败（非致命）"); }
            }
            if (_taobaoRpa?.IsInitialized == true)
            {
                try { await _taobaoRpa.EnsureLoginAsync(); _logger.Information("[RpaManager] ✅ 淘宝登录成功"); }
                catch (Exception ex) { _logger.Warning(ex, "[RpaManager] 淘宝登录失败（非致命）"); }
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[RpaManager] 快递助手登录失败");
            StatusChanged?.Invoke("RPA 登录异常");
            throw;
        }
    }

    /// <summary>关闭所有 RPA</summary>
    public async Task ShutdownAsync()
    {
        lock (_lock)
        {
            try { _kuaidiRpa?.Dispose(); } catch (Exception ex) { _logger.Warning(ex, "关闭快递助手 RPA 异常"); }
            try { _pddRpa?.Dispose(); } catch (Exception ex) { _logger.Warning(ex, "关闭拼多多 RPA 异常"); }
            try { _taobaoRpa?.Dispose(); } catch (Exception ex) { _logger.Warning(ex, "关闭淘宝 RPA 异常"); }
            _kuaidiRpa = null;
            _pddRpa = null;
            _taobaoRpa = null;

            // 关闭共享浏览器
            if (_ownsDriver && _sharedDriver != null)
            {
                try { _sharedDriver.Quit(); } catch (Exception ex) { _logger.Warning(ex, "关闭共享浏览器异常"); }
                _sharedDriver = null;
                _ownsDriver = false;
            }
            _config = null;
        }
        StatusChanged?.Invoke("RPA 已关闭");
        _logger.Information("[RpaManager] RPA 引擎已关闭");
        await Task.CompletedTask;
    }

    /// <summary>写 RPA 日志</summary>
    public void LogRpaAction(string rpaType, string target, string? orderNo,
        string action, string result, string? errorMessage = null)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using var conn = new Data.Database().CreateConnection();
                conn.Execute(@"
                    INSERT INTO rpa_logs (rpa_type, target, order_no, action, result, error_message)
                    VALUES (@Type, @Target, @Order, @Action, @Result, @Error)",
                    new { Type = rpaType, Target = target, Order = orderNo,
                          Action = action, Result = result, Error = errorMessage });
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "[RpaManager] 写入 RPA 日志失败");
            }
        });
    }

    private RpaConfig LoadConfig()
    {
        return new RpaConfig
        {
            BrowserMode      = _configService.Get("rpa", "rpa_browser_mode", "visible"),
            TriggerMode      = _configService.Get("rpa", "rpa_trigger_mode", "auto"),
            UseMock          = _configService.Get("rpa", "rpa_use_mock", "true") == "true",
            BrowserType      = _configService.Get("rpa", "rpa_browser_type", "Chrome"),
            GreenFlagIntervalMin = int.TryParse(_configService.Get("rpa", "rpa_green_flag_interval", "3"), out var g) ? g : 3,
            LogisticsIntervalMin = int.TryParse(_configService.Get("rpa", "rpa_logistics_interval", "30"), out var l) ? l : 30,
            SyncIntervalMin  = int.TryParse(_configService.Get("rpa", "rpa_sync_interval", "5"), out var s) ? s : 5,
            OperationDelaySec= int.TryParse(_configService.Get("rpa", "rpa_operation_delay", "2"), out var od) ? od : 2,
            PddQueryDelaySec = int.TryParse(_configService.Get("rpa", "rpa_pdd_query_delay", "5"), out var pd) ? pd : 5,
            TimeoutSeconds   = int.TryParse(_configService.Get("rpa", "rpa_timeout_seconds", "30"), out var t) ? t : 30,
            MaxRetries       = int.TryParse(_configService.Get("rpa", "rpa_max_retries", "3"), out var r) ? r : 3,
            LogisticsStallDays=int.TryParse(_configService.Get("rpa", "alert_logistics_stall_days", "3"), out var ls) ? ls : 3,
            GreenOvertimeDays=int.TryParse(_configService.Get("rpa", "alert_green_overtime_days", "5"), out var go) ? go : 5,
            MaxOrdersToProcess=int.TryParse(_configService.Get("rpa", "rpa_max_orders_to_process", "2"), out var mo) ? mo : 2,
            KuaidiHomeUrl    = _configService.Get("url", "kuaidi_url", "https://erp2.kuaidizs.cn/index.html"),
            PddOrdersUrl=_configService.Get("url", "pdd_order_url",
                "https://mobile.yangkeduo.com/orders.html"),
            TaobaoOrdersUrl=_configService.Get("url", "taobao_order_url",
                "https://buyertrade.taobao.com/trade/itemlist/list_bought_items.htm"),
            DefaultPurchasePlatform=_configService.Get("rpa", "default_purchase_platform", "pinduoduo"),
        };
    }

    /// <summary>创建共享 ChromeDriver（隐藏控制台、最大化、统一窗口）</summary>
    private static IWebDriver CreateSharedDriver(RpaConfig config)
    {
        var service = ChromeDriverService.CreateDefaultService();
        service.HideCommandPromptWindow = true;  // 隐藏控制台窗口

        var options = new ChromeOptions();
        if (config.BrowserMode == "headless")
            options.AddArgument("--headless=new");

        options.AddArgument("--start-maximized");           // 自动最大化
        options.AddArgument("--no-sandbox");
        options.AddArgument("--disable-dev-shm-usage");
        options.AddArgument("--disable-gpu");
        options.AddArgument("--lang=zh-CN");
        options.AddArgument("--disable-blink-features=AutomationControlled");

        var driver = new ChromeDriver(service, options);
        // 确保窗口最大化（备用）
        driver.Manage().Window.Maximize();
        return driver;
    }

    public void Dispose()
    {
        _ = ShutdownAsync();
    }
}
