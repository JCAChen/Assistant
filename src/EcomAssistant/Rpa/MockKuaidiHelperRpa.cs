using EcomAssistant.Data.Models;

namespace EcomAssistant.Rpa;

/// <summary>
/// 模拟快递助手 RPA — 用于开发和测试，生成仿真订单数据
/// </summary>
public class MockKuaidiHelperRpa : RpaBase, IKuaidiHelperRpa
{
    private readonly Random _rng = new();
    private bool _seeded;

    private static readonly string[] StoreNames = { "店铺A", "店铺B", "店铺C" };
    private static readonly string[] BuyerNames = { "张**", "李**", "王**", "赵**", "陈**" };
    private static readonly string[] Products = { "韩版T恤 白色 M码", "休闲裤 黑色 L码", "帆布鞋 米色 39码", "保温杯 500ml 不锈钢", "无线耳机 蓝牙5.3" };
    private static readonly string[] PurchaseNos = { "PDD24070100001", "PDD24070100002", "", "PDD24070100004", "" };
    private static readonly string[] ExpressComps = { "中通快递", "圆通速递", "韵达快递", "", "申通快递" };

    public override Task EnsureLoginAsync()
    {
        _logger.Information("[Mock] 快递助手模拟登录成功");
        return Task.CompletedTask;
    }

    public Task<List<SyncedOrder>> GetOrdersByFlagAsync(string flag, int storeId, int maxCount = 100)
    {
        var orders = GenerateMockOrders(storeId)
            .Where(o => o.Flag == flag)
            .Take(maxCount)
            .ToList();
        _logger.Information("[Mock] 读取 {Flag} 旗子订单 {Count} 条", flag, orders.Count);
        return Task.FromResult(orders);
    }

    public Task<List<SyncedOrder>> GetAllOrdersAsync(int storeId, int maxCount = 200,
        Func<List<SyncedOrder>, Task<bool>>? onPageProcessed = null)
    {
        var orders = GenerateMockOrders(storeId).Take(maxCount).ToList();
        _logger.Information("[Mock] 全量读取订单 {Count} 条", orders.Count);
        return Task.FromResult(orders);
    }

    public async Task<bool> SetFlagAsync(string taobaoOrderNo, string targetFlag)
    {
        await SimulateDelay();
        _logger.Information("[Mock] 订单 {Order} 旗子改为 {Flag}", taobaoOrderNo, targetFlag);
        return true;
    }

    public Task<bool> SetFlagOnCurrentPage(string taobaoOrderNo, string targetFlag)
    {
        _logger.Information("[Mock] 当前页订单 {Order} 旗子改为 {Flag}", taobaoOrderNo, targetFlag);
        return Task.FromResult(true);
    }

    public Task SwitchStoreAsync(string storeName)
    {
        _logger.Information("[Mock] 切换到店铺: {Store}", storeName);
        return Task.CompletedTask;
    }

    public override void Dispose()
    {
        _logger.Information("[Mock] 快递助手 RPA 已释放");
    }

    /// <summary>生成仿真订单数据（含各种旗子状态的订单）</summary>
    private List<SyncedOrder> GenerateMockOrders(int storeId)
    {
        if (_seeded) return _cachedOrders;
        _seeded = true;

        var flags = new[] { "white", "green", "purple", "blue", "red" };
        var now = DateTime.Now;
        var orders = new List<SyncedOrder>();

        for (int i = 0; i < 25; i++)
        {
            var flag = flags[i % flags.Length];
            var hasPurchase = flag != "white";
            var purchaseNo = hasPurchase ? $"PDD{now:yyMMdd}{i:D5}" : null;
            var logisticsText = flag switch
            {
                "purple" => "【派件中】您的快递正在派送中，派送员李师傅（电话138****1234）预计今日送达",
                "blue" => "【已签收】您的快递已被快递柜签收",
                "green" => hasPurchase ? "【已揽收】快递已揽收，正在发往分拣中心" : null,
                _ => null
            };

            orders.Add(new SyncedOrder
            {
                StoreId = storeId,
                TaobaoOrderNo = $"TB{now:yyMMdd}{i:D8}",
                BuyerInfo = $"{{\"name\":\"{BuyerNames[_rng.Next(BuyerNames.Length)]}\",\"phone\":\"138****{_rng.Next(1000,9999)}\"}}",
                ProductInfo = $"{{\"title\":\"{Products[_rng.Next(Products.Length)]}\",\"qty\":{_rng.Next(1,4)},\"price\":{_rng.Next(19,199)}}}",
                Flag = flag,
                FlagChangedAt = flag != "white" ? now.AddHours(-_rng.Next(1, 72)).ToString("yyyy-MM-dd HH:mm") : null,
                PurchaseNo = purchaseNo,
                ExpressCompany = hasPurchase ? ExpressComps[_rng.Next(ExpressComps.Length)] : null,
                ExpressNo = hasPurchase ? $"YT{now:yyMMdd}{_rng.Next(10000,99999)}" : null,
                LogisticsText = logisticsText,
                LogisticsUpdated = logisticsText != null ? now.AddMinutes(-_rng.Next(5, 120)).ToString("yyyy-MM-dd HH:mm") : null,
                SyncedAt = now.AddMinutes(-_rng.Next(1, 30)).ToString("yyyy-MM-dd HH:mm"),
                StoreName = StoreNames[storeId % StoreNames.Length],
            });
        }

        _cachedOrders = orders;
        return orders;
    }

    private List<SyncedOrder> _cachedOrders = new();
}
