namespace EcomAssistant.Data.Models;

public class ProductLink
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public string UrlRaw { get; set; } = string.Empty;
    public string UrlStd { get; set; } = string.Empty;
    public string UrlMd5 { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public int? CategoryId { get; set; }
    public int Status { get; set; }
    public double? ProductPrice { get; set; }
    public string Source { get; set; } = string.Empty;
    public string Operator { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string ListedAt { get; set; } = string.Empty;

    public string StatusDisplay => Status switch
    {
        0 => "待上架",
        1 => "已上架",
        2 => "已下架",
        3 => "废弃",
        _ => "未知"
    };

    public string CategoryName { get; set; } = string.Empty;
    public string PriceRange { get; set; } = string.Empty;

    /// <summary>UI 复选框选中状态（不持久化）</summary>
    public bool IsSelected { get; set; }
}
