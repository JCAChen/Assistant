using Serilog.Core;
using Serilog.Events;
using System;

namespace EcomAssistant.Views
{
    /// <summary>
    /// Serilog Sink - 将日志实时输出到 LogViewerWindow
    /// </summary>
    public class LogViewerSink : ILogEventSink
    {
        private readonly LogViewerWindow _logWindow;

        public LogViewerSink(LogViewerWindow logWindow)
        {
            _logWindow = logWindow ?? throw new ArgumentNullException(nameof(logWindow));
        }

        public void Emit(LogEvent logEvent)
        {
            try
            {
                if (_logWindow == null) return;

                var message = logEvent.RenderMessage();
                var level = logEvent.Level.ToString();

                // 格式化：[级别] 消息内容
                var formattedLog = $"[{level,-7}] {message}";

                // 如果有异常，追加异常信息
                if (logEvent.Exception != null)
                {
                    formattedLog += $"\n  └─ 异常: {logEvent.Exception.Message}";
                }

                _logWindow.AppendLog(formattedLog);
            }
            catch (Exception ex)
            {
                // 绝不能让 Sink 异常影响主日志流程
                System.Diagnostics.Debug.WriteLine($"[LogViewerSink] Emit 失败: {ex.Message}");
            }
        }
    }
}
