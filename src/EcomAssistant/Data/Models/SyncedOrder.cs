namespace EcomAssistant.Data.Models;

/// <summary>
/// 快递助手同步的订单（本地镜像）
/// </summary>
public class SyncedOrder
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public string TaobaoOrderNo { get; set; } = string.Empty;
    public string BuyerInfo { get; set; } = string.Empty;       // JSON
    public string ProductInfo { get; set; } = string.Empty;     // JSON
    public string Flag { get; set; } = "white";                 // white/green/purple/blue/red
    public string? FlagChangedAt { get; set; }
    public string? PurchaseNo { get; set; }                     // 采购单号
    public string? PurchasePlatform { get; set; }               // 采购平台: pinduoduo / taobao
    public string? ExpressCompany { get; set; }
    public string? ExpressNo { get; set; }
    public string? LogisticsText { get; set; }                  // 最新物流轨迹
    public string? LogisticsUpdated { get; set; }
    public string? SyncedAt { get; set; }

    // 以下为 ViewModel 展平字段（JOIN stores）
    public string StoreName { get; set; } = string.Empty;

    /// <summary>旗子显示名</summary>
    public string FlagDisplay => Flag switch
    {
        "white"  => "待采购",
        "green"  => "已采购",
        "purple" => "明日到货",
        "blue"   => "已发货",
        "red"    => "异常",
        _        => Flag
    };

    /// <summary>是否选中（UI 复选框）</summary>
    public bool IsSelected { get; set; }
}
