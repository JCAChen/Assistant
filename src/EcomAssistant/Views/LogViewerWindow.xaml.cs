using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EcomAssistant.Views
{
    /// <summary>
    /// LogViewerWindow.xaml 的交互逻辑
    /// 实时显示 Serilog 日志，使用队列+定时器确保线程安全
    /// </summary>
    public partial class LogViewerWindow : Window
    {
        private static LogViewerWindow? _instance;
        private static readonly object _lock = new();

        // 日志缓冲队列（线程安全）
        private readonly ConcurrentQueue<string> _logQueue = new();
        // UI 刷新定时器
        private readonly DispatcherTimer _flushTimer;
        // 是否已关闭
        private volatile bool _isClosed;

        public LogViewerWindow()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Closed += OnClosedHandler;

            // 每 50ms 刷新一次日志到 UI（低延迟 + 不卡 UI）
            _flushTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(50),
                DispatcherPriority.Background,
                FlushLogs,
                Dispatcher);
        }

        /// <summary>获取单例实例</summary>
        public static LogViewerWindow GetInstance()
        {
            lock (_lock)
            {
                if (_instance == null || _instance._isClosed)
                {
                    _instance = new LogViewerWindow();
                }
                return _instance;
            }
        }

        /// <summary>
        /// 追加日志到缓冲区（可从任意线程安全调用）
        /// </summary>
        public void AppendLog(string message)
        {
            if (_isClosed) return;

            var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
            _logQueue.Enqueue($"[{timestamp}] {message}");
            // 不需要主动刷新，由 Timer 统一处理
        }

        /// <summary>定时刷新：将队列中的日志刷入 UI</summary>
        private void FlushLogs(object? sender, EventArgs e)
        {
            if (_isClosed || _logQueue.IsEmpty) return;

            try
            {
                var lines = 0;
                while (_logQueue.TryDequeue(out var line))
                {
                    TxtLog.Text += line + "\n";
                    lines++;
                }

                if (lines > 0)
                {
                    // 自动滚动到底部
                    LogScrollViewer.ScrollToEnd();

                    // 更新行数统计
                    var lineCount = TxtLog.Text.Split('\n').Length - 1;
                    TxtLineCount.Text = $"{lineCount} 行";

                    // 限制最大行数防止 OOM
                    if (lineCount > 1000)
                    {
                        var allLines = TxtLog.Text.Split('\n');
                        TxtLog.Text = string.Join("\n", allLines[^500..]);
                    }
                }
            }
            catch (Exception ex)
            {
                // UI 可能正在销毁，忽略
                System.Diagnostics.Debug.WriteLine($"[LogViewer] FlushLogs 异常: {ex.Message}");
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _isClosed = false;
            _flushTimer.Start();
        }

        private void OnClosedHandler(object? sender, EventArgs e)
        {
            _isClosed = true;
            _flushTimer.Stop();
            lock (_lock) { _instance = null; }
        }

        /// <summary>清空日志</summary>
        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtLog.Text = "日志已清空\n";
            TxtLineCount.Text = "0 行";
            // 清空缓冲队列
            while (_logQueue.TryDequeue(out _)) { }
        }

        /// <summary>复制全部日志到剪贴板</summary>
        private void BtnCopyAll_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var text = TxtLog.Text;
                if (string.IsNullOrWhiteSpace(text))
                {
                    TxtStatus.Text = "没有日志可复制";
                    return;
                }

                Clipboard.SetText(text);
                TxtStatus.Text = $"已复制 {text.Length} 字符到剪贴板";
            }
            catch (Exception ex)
            {
                TxtStatus.Text = $"复制失败: {ex.Message}";
            }
        }
    }
}
