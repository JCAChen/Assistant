namespace EcomAssistant.Rpa;

/// <summary>
/// RPA 运行配置（从 system_config 读取）
/// </summary>
public class RpaConfig
{
    /// <summary>浏览器模式: headless / visible</summary>
    public string BrowserMode { get; set; } = "visible";

    /// <summary>触发模式: auto / manual</summary>
    public string TriggerMode { get; set; } = "auto";

    /// <summary>是否使用模拟 RPA（开发模式）</summary>
    public bool UseMock { get; set; } = true;

    /// <summary>浏览器类型: Chrome / Edge</summary>
    public string BrowserType { get; set; } = "Chrome";

    /// <summary>自动改绿旗扫描间隔（分钟）</summary>
    public int GreenFlagIntervalMin { get; set; } = 3;

    /// <summary>物流查询间隔（分钟）</summary>
    public int LogisticsIntervalMin { get; set; } = 30;

    /// <summary>快递助手同步间隔（分钟）</summary>
    public int SyncIntervalMin { get; set; } = 5;

    /// <summary>RPA 每单操作延迟（秒）</summary>
    public int OperationDelaySec { get; set; } = 2;

    /// <summary>拼多多每单查询间隔（秒）</summary>
    public int PddQueryDelaySec { get; set; } = 5;

    /// <summary>单次操作超时（秒）</summary>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>最大重试次数</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>物流停滞标红天数</summary>
    public int LogisticsStallDays { get; set; } = 3;

    /// <summary>绿旗超期弹窗天数</summary>
    public int GreenOvertimeDays { get; set; } = 5;

    /// <summary>
    /// 安全限制：每次操作最多处理的订单数（默认 2，防止 RPA 错误影响现有业务数据）
    /// 设置为 0 表示不限制
    /// </summary>
    public int MaxOrdersToProcess { get; set; } = 2;

    // ========== 双平台 URL ==========
    /// <summary>快递助手首页 URL</summary>
    public string KuaidiHomeUrl { get; set; } = "https://erp2.kuaidizs.cn/index.html";

    /// <summary>拼多多订单页 URL</summary>
    public string PddOrdersUrl { get; set; } = "https://mobile.yangkeduo.com/orders.html";

    /// <summary>淘宝已买到的宝贝 URL</summary>
    public string TaobaoOrdersUrl { get; set; } = "https://buyertrade.taobao.com/trade/itemlist/list_bought_items.htm";

    /// <summary>默认采购平台（用于没有明确标记的订单）</summary>
    public string DefaultPurchasePlatform { get; set; } = "pinduoduo";
}
