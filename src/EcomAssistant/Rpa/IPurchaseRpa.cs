namespace EcomAssistant.Rpa;

/// <summary>
/// 采购平台 RPA 统一接口（拼多多 / 淘宝）
/// </summary>
public interface IPurchaseRpa : IRpaEngine
{
    /// <summary>平台标识: pinduoduo / taobao</summary>
    string Platform { get; }

    /// <summary>查询单个采购订单的物流轨迹（返回结构化结果）</summary>
    Task<LogisticsResult> CheckLogisticsAsync(string purchaseNo);

    /// <summary>批量查询物流（优化效率）</summary>
    Task<Dictionary<string, LogisticsResult>> BatchCheckLogisticsAsync(List<string> purchaseNos);
}
