namespace EcomAssistant.Data.Models;

public class Store
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TaobaoNick { get; set; } = string.Empty;
    public string Remark { get; set; } = string.Empty;
    public int Status { get; set; } = 1;
    public int SortOrder { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}
