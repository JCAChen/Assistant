using System.Timers;
using EcomAssistant.Rpa;
using Serilog;
using Timer = System.Timers.Timer;

namespace EcomAssistant.Services;

/// <summary>
/// RPA 定时任务调度器：手动模式（初始化 + 按钮触发改绿旗/物流追踪）
/// 两个任务独立控制：改绿旗、改紫旗+物流单号
/// </summary>
public class RpaTimerService : IDisposable
{
    private readonly RpaManager _rpaManager;
    private readonly FlagRpaService _flagRpa;
    private readonly LogisticsRpaService _logisticsRpa;
    private readonly ILogger _logger;

    private int _currentStoreId;
    private bool _isInitialized;

    /// <summary>RPA 引擎是否已初始化</summary>
    public bool IsInitialized
    {
        get => _isInitialized;
        private set
        {
            _isInitialized = value;
            StatusChanged?.Invoke(_isInitialized ? "RPA 就绪" : "RPA 未启动");
        }
    }

    private bool _greenFlagRunning;
    /// <summary>改绿旗是否正在运行</summary>
    public bool IsGreenFlagRunning
    {
        get => _greenFlagRunning;
        private set { _greenFlagRunning = value; OnPropertyChanged(); }
    }

    private bool _logisticsRunning;
    /// <summary>物流追踪是否正在运行</summary>
    public bool IsLogisticsRunning
    {
        get => _logisticsRunning;
        private set { _logisticsRunning = value; OnPropertyChanged(); }
    }

    /// <summary>RPA 状态变更事件</summary>
    public event Action<string>? StatusChanged;

    /// <summary>属性变更事件</summary>
    public event Action? PropertyChanged;
    private void OnPropertyChanged() => PropertyChanged?.Invoke();

    /// <summary>操作日志事件（用于 UI 实时展示）</summary>
    public event Action<string>? LogMessage;

    public RpaTimerService(RpaManager rpaManager,
        FlagRpaService flagRpa, LogisticsRpaService logisticsRpa)
    {
        _rpaManager = rpaManager;
        _flagRpa = flagRpa;
        _logisticsRpa = logisticsRpa;
        _logger = Log.ForContext<RpaTimerService>();
    }

    /// <summary>初始化 RPA 引擎（创建浏览器、登录）</summary>
    public async Task InitializeAsync(int storeId)
    {
        if (_isInitialized) return;

        _currentStoreId = storeId;

        LogMessage?.Invoke("🚀 正在初始化 RPA 引擎...");
        _logger.Information("[RpaTimer] 开始初始化 RPA: StoreId={Sid}", storeId);

        try
        {
            if (!_rpaManager.IsInitialized)
                await _rpaManager.InitializeAsync();

            _logger.Information("[RpaTimer] 正在调用 EnsureAllLoginAsync...");
            await _rpaManager.EnsureAllLoginAsync();
            _logger.Information("[RpaTimer] EnsureAllLoginAsync 完成");

            _isInitialized = true;
            LogMessage?.Invoke("✅ RPA 引擎就绪，可手动执行改绿旗/物流追踪");
            _logger.Information("[RpaTimer] RPA 引擎初始化完成: StoreId={Sid}", storeId);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[RpaTimer] RPA 初始化失败");
            LogMessage?.Invoke($"❌ RPA 初始化失败: {ex.Message}");
            throw;
        }
    }

    /// <summary>手动执行：改绿旗扫描</summary>
    public async Task<int> RunGreenFlagAsync(int storeId)
    {
        if (!_rpaManager.IsInitialized)
        {
            LogMessage?.Invoke("⚠️ RPA 引擎未初始化，请先点击「初始化RPA」");
            return 0;
        }

        if (IsGreenFlagRunning)
        {
            LogMessage?.Invoke("⚠️ 改绿旗正在运行中，请等待完成");
            return 0;
        }

        IsGreenFlagRunning = true;
        try
        {
            LogMessage?.Invoke("🚩 开始改绿旗扫描...");
            _logger.Information("[RpaTimer] 🚩 手动改绿旗: StoreId={Sid}", storeId);

            var count = await _flagRpa.RunGreenFlagScanAsync(storeId);

            LogMessage?.Invoke($"✅ 改绿旗完成: {count} 单");
            _logger.Information("[RpaTimer] ✅ 手动改绿旗完成: {Count}", count);
            return count;
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"❌ 改绿旗异常: {ex.Message}");
            _logger.Error(ex, "[RpaTimer] 手动改绿旗异常");
            return 0;
        }
        finally
        {
            IsGreenFlagRunning = false;
        }
    }

    /// <summary>手动执行：物流追踪（改紫旗+写快递单号）</summary>
    public async Task<int> RunLogisticsAsync(int storeId)
    {
        if (!_rpaManager.IsInitialized)
        {
            LogMessage?.Invoke("⚠️ RPA 引擎未初始化，请先点击「初始化RPA」");
            return 0;
        }

        if (IsLogisticsRunning)
        {
            LogMessage?.Invoke("⚠️ 物流追踪正在运行中，请等待完成");
            return 0;
        }

        IsLogisticsRunning = true;
        try
        {
            LogMessage?.Invoke("📦 开始物流追踪（改紫旗+快递单号）...");
            _logger.Information("[RpaTimer] 📦 手动物流追踪: StoreId={Sid}", storeId);

            var count = await _logisticsRpa.RunLogisticsScanAsync(storeId);

            LogMessage?.Invoke($"✅ 物流追踪完成: {count} 单");
            _logger.Information("[RpaTimer] ✅ 手动物流追踪完成: {Count}", count);
            return count;
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"❌ 物流追踪异常: {ex.Message}");
            _logger.Error(ex, "[RpaTimer] 手动物流追踪异常");
            return 0;
        }
        finally
        {
            IsLogisticsRunning = false;
        }
    }

    /// <summary>停止 RPA（关闭浏览器）</summary>
    public async Task ShutdownAsync()
    {
        IsGreenFlagRunning = false;
        IsLogisticsRunning = false;
        IsInitialized = false;
        await _rpaManager.ShutdownAsync();
        LogMessage?.Invoke("RPA 已停止，浏览器已关闭");
        _logger.Information("[RpaTimer] RPA 已停止");
    }

    public void Dispose()
    {
        _ = ShutdownAsync();
    }
}
