namespace EcomAssistant.Data.Models;

public class LogisticsKeyword
{
    public int Id { get; set; }
    public string Keyword { get; set; } = string.Empty;
    public string Meaning { get; set; } = string.Empty;
    public int IsActive { get; set; } = 1;
    public int SortOrder { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}
