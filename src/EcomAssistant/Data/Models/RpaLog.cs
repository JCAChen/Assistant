namespace EcomAssistant.Data.Models;

/// <summary>
/// RPA 操作日志
/// </summary>
public class RpaLog
{
    public int Id { get; set; }
    public string RpaType { get; set; } = string.Empty;    // green_flag / logistics / sync
    public string? Target { get; set; }                      // kuaidi / pinduoduo
    public string? OrderNo { get; set; }
    public string? Action { get; set; }
    public string? Result { get; set; }                      // success / fail
    public string? ErrorMessage { get; set; }
    public string? CreatedAt { get; set; }
}
