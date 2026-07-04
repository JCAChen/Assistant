using System.Data;
using Dapper;
using EcomAssistant.Data;
using EcomAssistant.Data.Models;
using EcomAssistant.Rpa;
using Serilog;

namespace EcomAssistant.Services;

/// <summary>
/// 订单同步服务：从快递助手读取订单并持久化到本地 synced_orders 表
/// </summary>
public class OrderSyncService
{
    private readonly Database _db;
    private readonly RpaManager _rpaManager;
    private readonly ILogger _logger;

    public OrderSyncService(Database db, RpaManager rpaManager)
    {
        _db = db;
        _rpaManager = rpaManager;
        _logger = Log.ForContext<OrderSyncService>();
    }

    /// <summary>
    /// 全量同步：从 RPA 获取订单列表，写入本地数据库
    /// </summary>
    public async Task<(int NewCount, int UpdatedCount)> SyncOrdersAsync(int storeId)
    {
        if (_rpaManager.KuaidiRpa == null)
            throw new InvalidOperationException("RPA 尚未初始化，请先调用 RpaManager.InitializeAsync()");

        var orders = await _rpaManager.KuaidiRpa.GetAllOrdersAsync(storeId);

        // 安全限制：仅处理前 N 个订单，防止 RPA 错误影响现有业务
        var maxOrders = _rpaManager.CurrentConfig?.MaxOrdersToProcess ?? 2;
        if (maxOrders > 0 && orders.Count > maxOrders)
        {
            _logger.Warning("[OrderSync] 安全限制生效: 仅处理前 {Max} 个订单（总 {Total} 个）",
                maxOrders, orders.Count);
            orders = orders.Take(maxOrders).ToList();
        }

        int newCount = 0, updatedCount = 0;
        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();

        try
        {
            foreach (var order in orders)
            {
                var existing = conn.ExecuteScalar<int?>(
                    "SELECT id FROM synced_orders WHERE store_id=@s AND taobao_order_no=@o",
                    new { s = order.StoreId, o = order.TaobaoOrderNo }, tx);

                if (existing == null)
                {
                    conn.Execute(@"
                        INSERT INTO synced_orders
                            (store_id, taobao_order_no, buyer_info, product_info, flag,
                             flag_changed_at, purchase_no, express_company, express_no,
                             logistics_text, logistics_updated)
                        VALUES (@StoreId, @TaobaoOrderNo, @BuyerInfo, @ProductInfo, @Flag,
                                @FlagChangedAt, @PurchaseNo, @ExpressCompany, @ExpressNo,
                                @LogisticsText, @LogisticsUpdated)",
                        order, tx);
                    newCount++;
                }
                else
                {
                    conn.Execute(@"
                        UPDATE synced_orders SET
                            buyer_info=@BuyerInfo, product_info=@ProductInfo, flag=@Flag,
                            flag_changed_at=@FlagChangedAt, purchase_no=@PurchaseNo,
                            express_company=@ExpressCompany, express_no=@ExpressNo,
                            logistics_text=@LogisticsText, logistics_updated=@LogisticsUpdated
                        WHERE id=@id",
                        new { order.BuyerInfo, order.ProductInfo, order.Flag,
                              order.FlagChangedAt, order.PurchaseNo, order.ExpressCompany,
                              order.ExpressNo, order.LogisticsText, order.LogisticsUpdated,
                              id = existing.Value },
                        tx);
                    updatedCount++;
                }
            }

            tx.Commit();
            _rpaManager.LogRpaAction("sync", "kuaidi", null,
                "SyncOrders", "success", null);
        }
        catch (Exception ex)
        {
            tx.Rollback();
            _logger.Error(ex, "[OrderSync] 同步失败");
            _rpaManager.LogRpaAction("sync", "kuaidi", null,
                "SyncOrders", "fail", ex.Message);
            throw;
        }

        _logger.Information("[OrderSync] 同步完成: 新增 {New}, 更新 {Updated}", newCount, updatedCount);
        return (newCount, updatedCount);
    }

    /// <summary>
    /// 从本地数据库查询订单列表（用于看板展示）
    /// </summary>
    public (List<SyncedOrder> Items, int Total) GetOrders(int storeId,
        string? flagFilter = null, string? search = null,
        int page = 1, int pageSize = 50)
    {
        using var conn = _db.CreateConnection();

        var where = "WHERE o.store_id = @StoreId";
        var param = new DynamicParameters();
        param.Add("StoreId", storeId);

        if (!string.IsNullOrEmpty(flagFilter))
        {
            where += " AND o.flag = @Flag";
            param.Add("Flag", flagFilter);
        }

        if (!string.IsNullOrEmpty(search))
        {
            where += " AND (o.taobao_order_no LIKE @Search OR o.purchase_no LIKE @Search)";
            param.Add("Search", $"%{search}%");
        }

        var countSql = $"SELECT COUNT(*) FROM synced_orders o {where}";
        var total = conn.ExecuteScalar<int>(countSql, param);

        var dataSql = $@"
            SELECT o.*, COALESCE(s.name, '') AS StoreName
            FROM synced_orders o
            LEFT JOIN stores s ON o.store_id = s.id
            {where}
            ORDER BY o.id DESC
            LIMIT @Limit OFFSET @Offset";
        param.Add("Limit", pageSize);
        param.Add("Offset", (page - 1) * pageSize);

        var items = conn.Query<SyncedOrder>(dataSql, param).ToList();
        return (items, total);
    }

    /// <summary>
    /// 获取各旗子状态的订单数量（用于看板统计卡片）
    /// </summary>
    public Dictionary<string, int> GetFlagCounts(int storeId)
    {
        using var conn = _db.CreateConnection();
        var rows = conn.Query(@"
            SELECT flag, COUNT(*) AS cnt FROM synced_orders
            WHERE store_id = @StoreId
            GROUP BY flag",
            new { StoreId = storeId });

        var result = new Dictionary<string, int>
        {
            ["white"] = 0, ["green"] = 0, ["purple"] = 0,
            ["blue"] = 0, ["red"] = 0
        };

        foreach (var row in rows)
        {
            result[row.flag] = (int)row.cnt;
        }
        return result;
    }

    /// <summary>
    /// 获取白旗订单中"线下订单号"已填但旗子仍为白色的数量
    /// </summary>
    public int GetPendingGreenFlagCount(int storeId)
    {
        using var conn = _db.CreateConnection();
        return conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM synced_orders WHERE store_id=@s AND flag='white' AND purchase_no IS NOT NULL AND purchase_no != ''",
            new { s = storeId });
    }

    /// <summary>
    /// 获取绿旗超过指定天数的订单数量
    /// </summary>
    public int GetOvertimeGreenCount(int storeId, int days)
    {
        using var conn = _db.CreateConnection();
        return conn.ExecuteScalar<int>(@"
            SELECT COUNT(*) FROM synced_orders
            WHERE store_id=@s AND flag='green'
            AND flag_changed_at IS NOT NULL
            AND datetime(flag_changed_at) < datetime('now', 'localtime', @Days)",
            new { s = storeId, Days = $"-{days} days" });
    }
}
