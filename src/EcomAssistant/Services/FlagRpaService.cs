using Dapper;
using EcomAssistant.Data;
using EcomAssistant.Data.Models;
using EcomAssistant.Rpa;
using Serilog;

namespace EcomAssistant.Services;

/// <summary>
/// 自动改绿旗服务：监控快递助手中"线下订单号"有值但旗子仍为白色的订单，自动改绿旗
/// </summary>
public class FlagRpaService
{
    private readonly Database _db;
    private readonly RpaManager _rpaManager;
    private readonly ILogger _logger;

    public FlagRpaService(Database db, RpaManager rpaManager)
    {
        _db = db;
        _rpaManager = rpaManager;
        _logger = Log.ForContext<FlagRpaService>();
    }

    /// <summary>
    /// 执行一次自动改绿旗扫描
    /// 工作流程：
    /// 1. 从快递助手同步所有订单
    /// 2. 筛选出"有线下订单号(purchase_no)但旗子还不是绿色"的订单
    /// 3. 对每个订单执行 RPA 改绿旗
    /// </summary>
    public async Task<int> RunGreenFlagScanAsync(int storeId)
    {
        _logger.Information("[FlagRpa] 🚩 开始执行改绿旗扫描: StoreId={Sid}", storeId);
        
        if (_rpaManager.KuaidiRpa == null || !_rpaManager.KuaidiRpa.IsInitialized)
        {
            _logger.Warning("[FlagRpa] ❌ RPA 未初始化，跳过绿旗扫描");
            return 0;
        }

        _logger.Information("[FlagRpa] ✅ RPA 已初始化");
        int changed = 0;
        var maxOrders = _rpaManager.CurrentConfig?.MaxOrdersToProcess ?? 2;

        try
        {
            var allOrders = await _rpaManager.KuaidiRpa.GetAllOrdersAsync(storeId, 300,
                onPageProcessed: async (pageOrders) =>
                {
                    var needGreen = pageOrders
                        .Where(o => !string.IsNullOrWhiteSpace(o.PurchaseNo)
                                    && string.IsNullOrEmpty(o.Flag))
                        .ToList();

                    if (needGreen.Count == 0) return true;

                    int remaining = (maxOrders > 0) ? maxOrders - changed : int.MaxValue;
                    if (remaining <= 0) { _logger.Information("[FlagRpa] 已达上限 {Max}，停止", maxOrders); return false; }
                    if (remaining < needGreen.Count) needGreen = needGreen.Take(remaining).ToList();

                    _logger.Information("[FlagRpa] 📄 本页: 全部={Total}, 需改绿旗={Need}, 配额={Remaining}",
                        pageOrders.Count, needGreen.Count, remaining);

                    foreach (var order in needGreen)
                    {
                        try
                        {
                            _logger.Information("[FlagRpa] 🔄 改绿旗: Order={Order}, PurchaseNo={Pno}",
                                order.TaobaoOrderNo, order.PurchaseNo);

                            var success = await _rpaManager.KuaidiRpa
                                .SetFlagOnCurrentPage(order.TaobaoOrderNo, "green");

                            if (success)
                            {
                                var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                                using var conn = _db.CreateConnection();
                                conn.Execute(@"
                                    UPDATE synced_orders SET flag='green', flag_changed_at=@Now
                                    WHERE store_id=@Sid AND taobao_order_no=@Ord",
                                    new { Sid = storeId, Ord = order.TaobaoOrderNo, Now = now });

                                changed++;
                                _rpaManager.LogRpaAction("green_flag", "kuaidi",
                                    order.TaobaoOrderNo, "SetGreenFlag", "success");
                                _logger.Information("[FlagRpa] ✅ 改绿旗成功: {Order}", order.TaobaoOrderNo);
                            }
                            else
                            {
                                _logger.Warning("[FlagRpa] ❌ 改绿旗失败: {Order}", order.TaobaoOrderNo);
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.Error(ex, "[FlagRpa] ❌ 改绿旗异常: {Order}", order.TaobaoOrderNo);
                        }

                        if (maxOrders > 0 && changed >= maxOrders)
                        {
                            _logger.Information("[FlagRpa] 已达上限 {Max}，停止", maxOrders);
                            return false;
                        }
                    }

                    return true;
                });

            _logger.Information("[FlagRpa] 📥 全量同步完成: {Count} 条, 改绿旗 {Changed} 单",
                allOrders.Count, changed);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[FlagRpa] 绿旗扫描异常");
        }

        _logger.Information("[FlagRpa] ✅ 改绿旗扫描完成: {Count} 单", changed);
        return changed;
    }
}
