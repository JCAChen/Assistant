using System.Data;
using Dapper;

namespace EcomAssistant.Data.Migrations;

/// <summary>
/// Phase 2 数据库迁移：采购订单同步表 + RPA 日志 + 物流日志 + RPA 配置种子
/// </summary>
public static class Migration003_SyncedOrders
{
    public static void Run(IDbConnection conn)
    {
        // ── synced_orders ──
        var tableExists = conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='synced_orders'");
        if (tableExists == 0)
        {
            conn.Execute(@"
                CREATE TABLE synced_orders (
                    id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                    store_id            INTEGER NOT NULL,
                    taobao_order_no     TEXT NOT NULL,
                    buyer_info          TEXT,               -- JSON: {name, phone, address}
                    product_info        TEXT,               -- JSON: {title, sku, qty, price}
                    flag                TEXT DEFAULT 'white', -- white/green/purple/blue/red
                    flag_changed_at     TEXT,
                    purchase_no         TEXT,               -- 采购单号（快递助手「线下订单号」）
                    purchase_platform   TEXT DEFAULT 'pinduoduo',  -- 采购平台: pinduoduo / taobao
                    express_company     TEXT,
                    express_no          TEXT,
                    logistics_text      TEXT,               -- 最新物流轨迹全文
                    logistics_updated   TEXT,
                    synced_at           TEXT DEFAULT (datetime('now', 'localtime')),
                    FOREIGN KEY (store_id) REFERENCES stores(id),
                    UNIQUE (store_id, taobao_order_no)
                );

                CREATE INDEX idx_synced_flag ON synced_orders(flag);
                CREATE INDEX idx_synced_store_flag ON synced_orders(store_id, flag);
                CREATE INDEX idx_synced_purchase ON synced_orders(purchase_no);
            ");
        }

        // ── rpa_logs ──
        tableExists = conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='rpa_logs'");
        if (tableExists == 0)
        {
            conn.Execute(@"
                CREATE TABLE rpa_logs (
                    id              INTEGER PRIMARY KEY AUTOINCREMENT,
                    rpa_type        TEXT NOT NULL,          -- green_flag / logistics / sync
                    target          TEXT,                   -- kuaidi / pinduoduo
                    order_no        TEXT,
                    action          TEXT,
                    result          TEXT,                   -- success / fail
                    error_message   TEXT,
                    created_at      TEXT DEFAULT (datetime('now', 'localtime'))
                );

                CREATE INDEX idx_rpa_logs_type_date ON rpa_logs(rpa_type, created_at);
            ");
        }

        // ── logistics_logs ──
        tableExists = conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='logistics_logs'");
        if (tableExists == 0)
        {
            conn.Execute(@"
                CREATE TABLE logistics_logs (
                    id              INTEGER PRIMARY KEY AUTOINCREMENT,
                    order_id        INTEGER NOT NULL,
                    purchase_no     TEXT,
                    logistics_text  TEXT,
                    is_arriving     INTEGER DEFAULT 0,     -- 0/1
                    matched_keyword TEXT,
                    created_at      TEXT DEFAULT (datetime('now', 'localtime')),
                    FOREIGN KEY (order_id) REFERENCES synced_orders(id)
                );
            ");
        }

        // ── 种子 RPA 配置 ──
        SeedRpaConfig(conn);
    }

    private static void SeedRpaConfig(IDbConnection conn)
    {
        var seeds = new (string Key, string Value, string Desc)[]
        {
            ("rpa_browser_mode", "visible", "浏览器模式: headless/visible"),
            ("rpa_trigger_mode", "auto", "RPA 触发模式: auto/manual"),
            ("rpa_use_mock", "true", "是否使用模拟RPA: true/false（正式环境改为 false）"),
            ("rpa_browser_type", "Chrome", "浏览器类型: Chrome/Edge"),
            ("rpa_green_flag_interval", "3", "自动改绿旗扫描间隔(分钟)"),
            ("rpa_logistics_interval", "30", "物流查询间隔(分钟)"),
            ("rpa_sync_interval", "5", "快递助手数据同步间隔(分钟)"),
            ("rpa_operation_delay", "2", "RPA 每单操作延迟(秒)"),
            ("rpa_pdd_query_delay", "5", "拼多多每单查询间隔(秒)"),
            ("rpa_timeout_seconds", "30", "单次 RPA 操作超时(秒)"),
            ("rpa_max_retries", "3", "RPA 最大重试次数"),
            ("alert_logistics_stall_days", "3", "物流停滞标红天数"),
            ("alert_green_overtime_days", "5", "绿旗超期弹窗天数"),
            ("rpa_max_orders_to_process", "2", "安全限制：每次操作最多处理订单数（0=不限制）"),
        };

        foreach (var seed in seeds)
        {
            var exists = conn.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM system_config WHERE category='rpa' AND config_key=@k",
                new { k = seed.Key });
            if (exists == 0)
            {
                conn.Execute(@"
                    INSERT INTO system_config (category, config_key, config_value, config_desc)
                    VALUES ('rpa', @Key, @Value, @Desc)",
                    new { seed.Key, seed.Value, seed.Desc });
            }
        }
    }
}
