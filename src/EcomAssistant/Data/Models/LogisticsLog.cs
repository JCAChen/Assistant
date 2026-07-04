namespace EcomAssistant.Data.Models;

/// <summary>
/// 物流查询日志
/// </summary>
public class LogisticsLog
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string? PurchaseNo { get; set; }
    public string? LogisticsText { get; set; }
    public int IsArriving { get; set; }                     // 0/1
    public string? MatchedKeyword { get; set; }
    public string? CreatedAt { get; set; }
}
