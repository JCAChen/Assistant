namespace EcomAssistant.Rpa;

/// <summary>
/// 物流查询结果
/// </summary>
public class LogisticsResult
{
    /// <summary>快递单号（从物流详情中提取）</summary>
    public string TrackingNo { get; set; } = "";

    /// <summary>物流状态文本（最新一条轨迹）</summary>
    public string StatusText { get; set; } = "";

    /// <summary>完整物流轨迹（所有行）</summary>
    public string RawText { get; set; } = "";

    /// <summary>是否已发货（匹配到"已发货"等关键词）</summary>
    public bool IsShipped { get; set; }

    /// <summary>是否查询成功</summary>
    public bool Success { get; set; }

    /// <summary>错误信息</summary>
    public string ErrorMessage { get; set; } = "";

    public static LogisticsResult Failed(string error)
        => new() { Success = false, ErrorMessage = error };

    public static LogisticsResult Ok(string statusText, string rawText, string trackingNo = "", bool isShipped = false)
        => new()
        {
            Success = true,
            StatusText = statusText,
            RawText = rawText,
            TrackingNo = trackingNo,
            IsShipped = isShipped
        };
}
