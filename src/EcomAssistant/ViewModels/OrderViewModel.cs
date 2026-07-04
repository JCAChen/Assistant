using System.Windows;
using System.Windows.Input;
using EcomAssistant.Services;

namespace EcomAssistant.ViewModels;

public class OrderViewModel : ViewModelBase
{
    private readonly RpaTimerService _rpaTimer;

    // RPA 状态
    private string _rpaStatus = "未启动";
    private bool _isRpaRunning;
    private string _rpaLog = string.Empty;

    public int StoreId { get; set; }

    // RPA 状态
    public string RpaStatus { get => _rpaStatus; set => SetProperty(ref _rpaStatus, value); }
    public bool IsRpaRunning { get => _isRpaRunning; set => SetProperty(ref _isRpaRunning, value); }
    public string RpaLog { get => _rpaLog; set => SetProperty(ref _rpaLog, value); }

    // 命令（系统管理页面也使用这些命令）
    public ICommand StartRpaCommand { get; }
    public ICommand StopRpaCommand { get; }
    public ICommand SyncOrdersCommand { get; }
    public ICommand GreenFlagCommand { get; }
    public ICommand LogisticsCommand { get; }

    public OrderViewModel(RpaTimerService rpaTimer)
    {
        _rpaTimer = rpaTimer;

        StartRpaCommand = new RelayCommand(async _ => await StartRpa());
        StopRpaCommand = new RelayCommand(async _ => await StopRpa());
        SyncOrdersCommand = new RelayCommand(async _ => await ManualSync());
        GreenFlagCommand = new RelayCommand(async _ => await ManualGreenFlag());
        LogisticsCommand = new RelayCommand(async _ => await ManualLogistics());

        // 订阅 RPA 状态事件
        _rpaTimer.StatusChanged += OnRpaStatusChanged;
        _rpaTimer.LogMessage += OnRpaLogMessage;
        _rpaTimer.PropertyChanged += () =>
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                IsRpaRunning = _rpaTimer.IsGreenFlagRunning || _rpaTimer.IsLogisticsRunning;
            });
        };
    }

    private async Task StartRpa()
    {
        if (StoreId == 0) { RpaLog = "请先选择店铺"; return; }
        
        try
        {
            RpaLog = "正在初始化 RPA 引擎（打开浏览器+登录）...";
            await _rpaTimer.InitializeAsync(StoreId);
            IsRpaRunning = false; // 初始化完成，等待手动触发
            RpaStatus = "就绪";
            RpaLog = "✅ RPA 引擎就绪，可手动执行改绿旗/物流追踪";
        }
        catch (Exception ex)
        {
            RpaLog = $"初始化失败: {ex.Message}";
            RpaStatus = "初始化失败";
        }
    }

    private async Task StopRpa()
    {
        try
        {
            await _rpaTimer.ShutdownAsync();
            IsRpaRunning = false;
            RpaStatus = "已停止";
            RpaLog = "RPA 已停止，浏览器已关闭";
        }
        catch (Exception ex)
        {
            RpaLog = $"停止失败: {ex.Message}";
        }
    }

    private async Task ManualSync()
    {
        if (StoreId == 0) { RpaLog = "请先选择店铺"; return; }
        RpaLog = "订单同步已废弃（使用实时RPA）";
        await Task.CompletedTask;
    }

    public async Task ManualGreenFlag()
    {
        if (StoreId == 0) { RpaLog = "请先选择店铺"; return; }
        
        try
        {
            RpaLog = "🚩 正在扫描白旗订单并改为绿旗...";
            var count = await _rpaTimer.RunGreenFlagAsync(StoreId);
            RpaLog = $"改绿旗完成: {count} 单";
        }
        catch (Exception ex)
        {
            RpaLog = $"改绿旗失败: {ex.Message}";
        }
    }

    public async Task ManualLogistics()
    {
        if (StoreId == 0) { RpaLog = "请先选择店铺"; return; }
        
        try
        {
            RpaLog = "📦 正在查询物流（改紫旗+写快递单号）...";
            var count = await _rpaTimer.RunLogisticsAsync(StoreId);
            RpaLog = $"物流追踪完成: {count} 单";
        }
        catch (Exception ex)
        {
            RpaLog = $"物流追踪失败: {ex.Message}";
        }
    }

    private void ToggleAutoMode()
    {
        // 已废弃：手动模式
    }

    private void OnRpaStatusChanged(string status)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            RpaStatus = status;
        });
    }

    private void OnRpaLogMessage(string msg)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var timestamp = DateTime.Now.ToString("HH:mm:ss");
            var newLine = $"[{timestamp}] {msg}";
            
            RpaLog = string.IsNullOrEmpty(RpaLog) 
                ? newLine 
                : RpaLog + "\n" + newLine;
            
            var lines = RpaLog.Split('\n');
            if (lines.Length > 100)
            {
                RpaLog = string.Join("\n", lines.Skip(lines.Length - 100));
            }
        });
    }
}
