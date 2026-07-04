using System.Data;
using Dapper;
using EcomAssistant.Data;
using EcomAssistant.Rpa;
using Serilog;

namespace EcomAssistant.Services;

/// <summary>
/// 物流追踪服务：按采购平台查物流（拼多多/淘宝）→ 关键词匹配 → 自动改紫旗/红旗
/// </summary>
public class LogisticsRpaService
{
    private readonly Database _db;
    private readonly RpaManager _rpaManager;
    private readonly ConfigService _configService;
    private readonly ILogger _logger;

    public LogisticsRpaService(Database db, RpaManager rpaManager, ConfigService configService)
    {
        _db = db;
        _rpaManager = rpaManager;
        _configService = configService;
        _logger = Log.ForContext<LogisticsRpaService>();
    }

    /// <summary>
    /// 执行一次物流查询扫描（支持双平台路由）
    /// </summary>
    public async Task<int> RunLogisticsScanAsync(int storeId)
    {
        var config = _rpaManager.CurrentConfig ?? new RpaConfig();
        int processed = 0;

        try
        {
            // 1. 拉取所有绿旗订单（有采购单号）
            using var conn = _db.CreateConnection();
            var greenOrders = conn.Query<Data.Models.SyncedOrder>(@"
                SELECT * FROM synced_orders
                WHERE store_id=@Sid AND flag='green'
                AND purchase_no IS NOT NULL AND purchase_no != ''",
                new { Sid = storeId }).ToList();

            _logger.Information("[Logistics] 需查询物流的绿旗订单: {Count}", greenOrders.Count);

            // 安全限制：仅处理前 N 个订单
            var maxOrders = config.MaxOrdersToProcess;
            if (maxOrders > 0 && greenOrders.Count > maxOrders)
            {
                _logger.Warning("[Logistics] 安全限制生效: 仅处理前 {Max} 个（共 {Total} 个绿旗订单）",
                    maxOrders, greenOrders.Count);
                greenOrders = greenOrders.Take(maxOrders).ToList();
            }

            // 2. 加载关键词库
            var keywords = GetActiveKeywords();

            // 3. 按平台分组（根据采购单号格式判断：拼多多含"-"，淘宝不含）
            var pddOrders = greenOrders.Where(o =>
                !string.IsNullOrEmpty(o.PurchaseNo) && o.PurchaseNo.Contains("-")).ToList();
            var tbOrders = greenOrders.Where(o =>
                !string.IsNullOrEmpty(o.PurchaseNo) && !o.PurchaseNo.Contains("-")).ToList();

            _logger.Information("[Logistics] 按平台分组: 拼多多={Pdd}, 淘宝={Tb}", pddOrders.Count, tbOrders.Count);

            // 确保快递助手已登录（后续写回快递单号需要）
            if (_rpaManager.KuaidiRpa?.IsInitialized == true)
            {
                try { await _rpaManager.KuaidiRpa.EnsureLoginAsync(); }
                catch (Exception ex) { _logger.Warning(ex, "[Logistics] 快递助手登录失败，将跳过快递单号写回"); }
            }

            // 处理拼多多订单
            processed += await ProcessOrdersByPlatformAsync(pddOrders, keywords, conn, config, "pinduoduo");
            // 处理淘宝订单
            processed += await ProcessOrdersByPlatformAsync(tbOrders, keywords, conn, config, "taobao");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[Logistics] 物流扫描异常");
        }

        _logger.Information("[Logistics] 物流扫描完成: {Count} 单", processed);
        return processed;
    }

    /// <summary>
    /// 按指定平台批量处理订单的物流查询
    /// </summary>
    private async Task<int> ProcessOrdersByPlatformAsync(
        List<Data.Models.SyncedOrder> orders,
        List<string> keywords,
        System.Data.IDbConnection conn,
        RpaConfig config,
        string platform)
    {
        int count = 0;

        // 获取对应平台的 RPA 实例
        IPurchaseRpa? rpa = null;
        if (platform == "pinduoduo")
        {
            rpa = _rpaManager.PddRpa;
            if (rpa == null || !rpa.IsInitialized)
                _logger.Warning("[Logistics] 拼多多 RPA 未初始化，跳过 {Count} 个拼多多订单", orders.Count);
        }
        else if (platform == "taobao")
        {
            rpa = _rpaManager.TaobaoRpa;
            if (rpa == null || !rpa.IsInitialized)
                _logger.Warning("[Logistics] 淘宝 RPA 未初始化，跳过 {Count} 个淘宝订单", orders.Count);
        }

        if (rpa == null || !rpa.IsInitialized) return 0;

        foreach (var order in orders)
        {
            try
            {
                // 确保对应平台的浏览器已登录
                await rpa.EnsureLoginAsync();

                // RPA 查物流（返回结构化结果，含快递单号）
                var logistics = await rpa.CheckLogisticsAsync(order.PurchaseNo!);

                if (!logistics.Success)
                {
                    _logger.Warning("[Logistics][{Plat}] 查询失败: {Order}, {Error}",
                        platform, order.TaobaoOrderNo, logistics.ErrorMessage);
                    _rpaManager.LogRpaAction("logistics", platform,
                        order.TaobaoOrderNo, "CheckLogistics", "fail", logistics.ErrorMessage);
                    continue;
                }

                // 关键词匹配
                var matchedKeyword = MatchKeyword(logistics.StatusText, keywords);
                bool isArriving = matchedKeyword != null || logistics.IsShipped;

                // 写物流查询日志
                conn.Execute(@"
                    INSERT INTO logistics_logs (order_id, purchase_no, logistics_text, is_arriving, matched_keyword)
                    VALUES (@Oid, @Pno, @Text, @IsA, @Kw)",
                    new
                    {
                        Oid = order.Id,
                        Pno = order.PurchaseNo,
                        Text = logistics.RawText,
                        IsA = isArriving ? 1 : 0,
                        Kw = matchedKeyword
                    });

                var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

                if (isArriving)
                {
                    // 已发货 → 改紫旗 + 写回快递单号到快递助手线下备注
                    if (_rpaManager.KuaidiRpa?.IsInitialized == true)
                    {
                        try
                        {
                            // 写回快递单号到快递助手
                            if (!string.IsNullOrEmpty(logistics.TrackingNo))
                            {
                                await _rpaManager.KuaidiRpa.SetFlagAsync(
                                    order.TaobaoOrderNo, "purple");
                                _logger.Information("[Logistics][{Plat}] 快递单号 {TrackingNo} 已写回订单 {Order}",
                                    platform, logistics.TrackingNo, order.TaobaoOrderNo);
                            }
                            else
                            {
                                await _rpaManager.KuaidiRpa.SetFlagAsync(
                                    order.TaobaoOrderNo, "purple");
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.Warning(ex, "[Logistics][{Plat}] 改紫旗失败: {Order}", platform, order.TaobaoOrderNo);
                        }
                    }

                    conn.Execute(@"
                        UPDATE synced_orders SET flag='purple', flag_changed_at=@Now,
                            logistics_text=@Text, logistics_updated=@Now,
                            express_no=@TrackingNo
                        WHERE id=@Id",
                        new { Now = now, Text = logistics.RawText, TrackingNo = logistics.TrackingNo, order.Id });

                    _rpaManager.LogRpaAction("logistics", platform,
                        order.TaobaoOrderNo, "SetPurpleFlag", "success");
                    _logger.Information("[Logistics][{Plat}] 改紫旗: {Order}, 快递单号: {Tno}, 匹配关键词: {Kw}",
                        platform, order.TaobaoOrderNo, logistics.TrackingNo, matchedKeyword);
                }
                else
                {
                    // 检查是否物流停滞超 N 天
                    bool isStalled = IsStalled(order, config.LogisticsStallDays);

                    if (isStalled)
                    {
                        if (_rpaManager.KuaidiRpa?.IsInitialized == true)
                        {
                            try
                            {
                                await _rpaManager.KuaidiRpa.SetFlagAsync(
                                    order.TaobaoOrderNo, "red");
                            }
                            catch (Exception ex)
                            {
                                _logger.Warning(ex, "[Logistics][{Plat}] 标红旗失败: {Order}", platform, order.TaobaoOrderNo);
                            }
                        }
                        conn.Execute(@"
                            UPDATE synced_orders SET flag='red', flag_changed_at=@Now,
                                logistics_text=@Text, logistics_updated=@Now,
                                express_no=@TrackingNo
                            WHERE id=@Id",
                            new { Now = now, Text = logistics.RawText, TrackingNo = logistics.TrackingNo, order.Id });

                        _rpaManager.LogRpaAction("logistics", platform,
                            order.TaobaoOrderNo, "SetRedFlag_Stalled", "success");
                        _logger.Warning("[Logistics][{Plat}] 标红旗(物流停滞): {Order}", platform, order.TaobaoOrderNo);
                    }
                    else
                    {
                        // 仅更新物流轨迹
                        conn.Execute(@"
                            UPDATE synced_orders SET logistics_text=@Text, logistics_updated=@Now,
                                express_no=@TrackingNo
                            WHERE id=@Id",
                            new { Text = logistics.RawText, Now = now, TrackingNo = logistics.TrackingNo, order.Id });
                    }
                }

                count++;
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "[Logistics][{Plat}] 查询失败: {Order}, {Purchase}",
                    platform, order.TaobaoOrderNo, order.PurchaseNo);
                _rpaManager.LogRpaAction("logistics", platform,
                    order.TaobaoOrderNo, "CheckLogistics", "fail", ex.Message);
            }

            await Task.Delay(config.PddQueryDelaySec * 1000);
        }

        return count;
    }

    /// <summary>获取启用的物流关键词列表</summary>
    private List<string> GetActiveKeywords()
    {
        try
        {
            using var conn = _db.CreateConnection();
            return conn.Query<string>(
                "SELECT keyword FROM logistics_keywords WHERE is_active=1 ORDER BY sort_order")
                .ToList();
        }
        catch
        {
            // 如果表还不存在，返回默认关键词
            return new List<string>
            {
                "已发货", "派件中", "正在派送", "已到达", "出库", "派送员",
                "预计明日送达", "即将送达", "已放入快递柜"
            };
        }
    }

    /// <summary>对物流轨迹文本做关键词匹配，返回首个命中关键词</summary>
    private static string? MatchKeyword(string logisticsText, List<string> keywords)
    {
        if (string.IsNullOrEmpty(logisticsText)) return null;
        var firstLine = logisticsText.Split('\n')[0];
        return keywords.FirstOrDefault(kw => firstLine.Contains(kw));
    }

    /// <summary>判断订单是否物流停滞超过指定天数</summary>
    private static bool IsStalled(Data.Models.SyncedOrder order, int stallDays)
    {
        if (string.IsNullOrEmpty(order.FlagChangedAt)) return false;
        if (!DateTime.TryParse(order.FlagChangedAt, out var changedAt)) return false;
        return (DateTime.Now - changedAt).TotalDays >= stallDays;
    }
}
