namespace EcomAssistant.Rpa;

/// <summary>
/// 模拟拼多多 RPA — 用于开发和测试，返回仿真物流信息
/// </summary>
public class MockPinduoduoRpa : RpaBase, IPinduoduoRpa
{
    public string Platform => "pinduoduo";
    private readonly Random _rng = new();

    private static readonly string[] LogisticsTemplates =
    {
        "【派件中】您的快递正在派送中，派送员张师傅（电话138****5678）预计今日送达",
        "【已到达】您的快递已到达【杭州市西湖区】派送网点，正在安排派送",
        "【运输中】您的快递已从【广州分拣中心】发出，正在发往【杭州分拣中心】",
        "【已发货】快递已由【中通快递】揽收，快递单号 SF1234567890123",
        "【派件中】您的快递正在派送中，预计明日送达，请您保持电话畅通",
        "【即将送达】您的快递已到达最后一个中转站，预计2小时内送达",
        "【已签收】您的快递已由快递柜签收，取件码: 8***2",
        "【已发货】您的快递单号 YT9876543210987 已从【义乌分拣中心】发出",
        "【异常】您的快递因收件地址不详，请联系快递员确认",
        "【已放入快递柜】您的快递已放入丰巢快递柜，取件码: 3***7",
    };

    public override Task EnsureLoginAsync()
    {
        _logger.Information("[Mock] 拼多多模拟登录成功");
        return Task.CompletedTask;
    }

    public async Task<LogisticsResult> CheckLogisticsAsync(string purchaseNo)
    {
        await Task.Delay(200 + _rng.Next(0, 500));
        var text = LogisticsTemplates[_rng.Next(LogisticsTemplates.Length)];

        // 模拟快递单号
        string[] mockTrackingNos = { "SF1234567890123", "YT9876543210987", "ZTO20240703001", "JD20240703001" };
        var trackingNo = text.Contains("单号") ? mockTrackingNos[_rng.Next(mockTrackingNos.Length)] : "";

        bool isShipped = text.Contains("已发货") || text.Contains("派件") ||
                         text.Contains("运输中") || text.Contains("揽收");

        _logger.Information("[Mock-Pdd] 查询物流 {Purchase}: 单号={Tno}, 状态={Status}",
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
        _logger.Information("[Mock] 拼多多 RPA 已释放");
    }
}
