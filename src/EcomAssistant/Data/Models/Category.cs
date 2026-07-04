namespace EcomAssistant.Data.Models;

public class Category
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public int ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public double? Price { get; set; }

    public string PriceDisplay =>
        Price.HasValue
            ? $"{Price.Value:F0} 元"
            : "未设置";
}
