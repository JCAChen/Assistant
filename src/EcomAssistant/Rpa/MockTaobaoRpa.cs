namespace EcomAssistant.Rpa;

/// <summary>
/// 模拟淘宝采购 RPA — 用于开发和测试，返回仿真物流信息
/// </summary>
public class MockTaobaoRpa : RpaBase, ITaobaoRpa
{
    public string Platform => "taobao";

    private readonly Random _rng = new();

    private static readonly string[] LogisticsTemplates =
    {
        "【已揽收】您的包裹已被【圆通快递】揽收，快递单号 YT20240703001",
        "【运输中】您的快递已从【杭州转运中心】发出，正在运往目的地",
        "【派件中】您的快递由派件员李师傅（电话139****8888）配送中",
        "【已签收】您的快件已签收，签收人：本人。感谢使用淘宝购物！",
        "【已发货】您的快递单号 EMS123456789CN 已从【上海市浦东新区】营业网点发出",
        "【运输中】快递已从【义乌分拨中心】发出，预计1-2天送达",
        "【派送中】快递员正在为您派送，请保持手机畅通",
        "【已放入菜鸟驿站】您的快递已存放至菜鸟驿站（XX小区店），凭取件码 6-*** 取出",
        "【异常】快递因地址不详/联系方式异常暂停配送，请联系卖家处理",
    };

    public override Task EnsureLoginAsync()
    {
        _logger.Information("[Mock-Taobao] 模拟登录成功");
        return Task.CompletedTask;
    }

    public async Task<LogisticsResult> CheckLogisticsAsync(string purchaseNo)
    {
        await Task.Delay(200 + _rng.Next(0, 500));
        var text = LogisticsTemplates[_rng.Next(LogisticsTemplates.Length)];

        string[] mockTrackingNos = { "YT20240703001", "EMS123456789CN", "SF20240703001", "ZTO20240703001" };
        var trackingNo = text.Contains("单号") ? mockTrackingNos[_rng.Next(mockTrackingNos.Length)] : "";

        bool isShipped = text.Contains("已发货") || text.Contains("派件") ||
                         text.Contains("运输中") || text.Contains("揽收");

        _logger.Information("[Mock-Taobao] 查询物流 {Purchase}: 单号={Tno}, 状态={Status}",
            purchaseNo, trackingNo, text[..Math.Min(text.Length, 30)]);

        return new LogisticsResult
        {
            Success = true,
            TrackingNo = trackingNo,
            StatusText = text.Split('\n')[0],
            RawText = text,
            IsShipped = isShipped
        };
    }

    public async Task<Dictionary<string, LogisticsResult>> BatchCheckLogisticsAsync(List<string> purchaseNos)
    {
        var results = new Dictionary<string, LogisticsResult>();
        foreach (var no in purchaseNos)
        {
            results[no] = await CheckLogisticsAsync(no);
            await Task.Delay(Config.PddQueryDelaySec * 100);
        }
        return results;
    }

    public override void Dispose()
    {
        _logger.Information("[Mock-Taobao] 淘宝 RPA 已释放");
    }
}
