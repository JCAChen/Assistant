namespace EcomAssistant.Data.Models;

public class SystemConfig
{
    public int Id { get; set; }
    public string Category { get; set; } = string.Empty;
    public string ConfigKey { get; set; } = string.Empty;
    public string ConfigValue { get; set; } = string.Empty;
    public string ConfigDesc { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public int IsActive { get; set; } = 1;
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}
