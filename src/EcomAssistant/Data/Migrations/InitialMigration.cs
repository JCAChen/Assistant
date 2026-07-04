using System.Data;
using Dapper;

namespace EcomAssistant.Data.Migrations;

public static class InitialMigration
{
    public static void Run(IDbConnection conn)
    {
        conn.Execute(@"
            CREATE TABLE IF NOT EXISTS users (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                username    TEXT UNIQUE NOT NULL,
                password    TEXT NOT NULL,
                role        TEXT DEFAULT 'admin',
                created_at  TEXT DEFAULT (datetime('now','localtime'))
            );

            CREATE TABLE IF NOT EXISTS stores (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                name        TEXT NOT NULL,
                taobao_nick TEXT,
                remark      TEXT,
                status      INTEGER DEFAULT 1,
                sort_order  INTEGER DEFAULT 0,
                created_at  TEXT DEFAULT (datetime('now','localtime'))
            );

            CREATE TABLE IF NOT EXISTS user_stores (
                user_id     INTEGER NOT NULL,
                store_id    INTEGER NOT NULL,
                PRIMARY KEY (user_id, store_id),
                FOREIGN KEY (user_id) REFERENCES users(id),
                FOREIGN KEY (store_id) REFERENCES stores(id)
            );

            CREATE INDEX IF NOT EXISTS idx_stores_status ON stores(status, sort_order);

            CREATE TABLE IF NOT EXISTS categories (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                store_id    INTEGER NOT NULL,
                parent_id   INTEGER DEFAULT 0,
                name        TEXT NOT NULL,
                sort_order  INTEGER DEFAULT 0,
                price       REAL,
                FOREIGN KEY (store_id) REFERENCES stores(id)
            );

            CREATE TABLE IF NOT EXISTS product_links (
                id              INTEGER PRIMARY KEY AUTOINCREMENT,
                store_id        INTEGER NOT NULL,
                url_raw         TEXT NOT NULL,
                url_std         TEXT,
                url_md5         TEXT NOT NULL,
                platform        TEXT,
                product_id      TEXT,
                category_id     INTEGER,
                status          INTEGER DEFAULT 0,
                product_price   REAL,
                source          TEXT,
                operator        TEXT,
                created_at      TEXT DEFAULT (datetime('now','localtime')),
                listed_at       TEXT,
                FOREIGN KEY (store_id) REFERENCES stores(id),
                FOREIGN KEY (category_id) REFERENCES categories(id)
            );

            CREATE UNIQUE INDEX IF NOT EXISTS uq_links_store_md5
                ON product_links(store_id, url_md5);

            CREATE INDEX IF NOT EXISTS idx_links_store_status
                ON product_links(store_id, status);
            CREATE INDEX IF NOT EXISTS idx_links_store_category
                ON product_links(store_id, category_id);
            CREATE INDEX IF NOT EXISTS idx_links_store_date
                ON product_links(store_id, created_at);
            CREATE INDEX IF NOT EXISTS idx_links_store_listed
                ON product_links(store_id, listed_at);

            CREATE TABLE IF NOT EXISTS system_config (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                category     TEXT NOT NULL,
                config_key   TEXT NOT NULL,
                config_value TEXT,
                config_desc  TEXT,
                sort_order   INTEGER DEFAULT 0,
                is_active    INTEGER DEFAULT 1,
                created_at   TEXT DEFAULT (datetime('now','localtime')),
                updated_at   TEXT DEFAULT (datetime('now','localtime')),
                UNIQUE (category, config_key)
            );

            CREATE TABLE IF NOT EXISTS logistics_keywords (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                keyword    TEXT NOT NULL,
                meaning    TEXT,
                is_active  INTEGER DEFAULT 1,
                sort_order INTEGER DEFAULT 0,
                created_at TEXT DEFAULT (datetime('now','localtime'))
            );

            CREATE TABLE IF NOT EXISTS rpa_logs (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                rpa_type     TEXT NOT NULL,
                target       TEXT,
                order_no     TEXT,
                action       TEXT,
                result       TEXT,
                error_message TEXT,
                created_at   TEXT DEFAULT (datetime('now','localtime'))
            );

            CREATE INDEX IF NOT EXISTS idx_rpa_logs_type_date ON rpa_logs(rpa_type, created_at);
        ");

        Seed(conn);
    }

    private static void Seed(IDbConnection conn)
    {
        var userCount = conn.ExecuteScalar<int>("SELECT COUNT(*) FROM users");
        if (userCount == 0)
        {
            var hash = BCrypt.Net.BCrypt.HashPassword("admin123");
            conn.Execute(
                "INSERT INTO users (username, password, role) VALUES (@u, @p, @r)",
                new { u = "admin", p = hash, r = "admin" });
        }

        var cfgCount = conn.ExecuteScalar<int>("SELECT COUNT(*) FROM system_config");
        if (cfgCount == 0)
        {
            var configs = new[]
            {
                new { cat = "url", key = "kuaidi_url", val = "", desc = "快递助手网页版地址" },
                new { cat = "url", key = "pdd_order_url", val = "https://mobile.yangkeduo.com/orders.html", desc = "拼多多订单查询页地址" },
                new { cat = "url", key = "taobao_order_url", val = "https://buyertrade.taobao.com/trade/itemlist/list_bought_items.htm", desc = "淘宝已买到的宝贝页地址" },
                new { cat = "rpa", key = "green_flag_interval_min", val = "3", desc = "自动改绿旗扫描频率(分钟)" },
                new { cat = "rpa", key = "logistics_interval_min", val = "30", desc = "物流查询频率(分钟)" },
                new { cat = "rpa", key = "rpa_op_delay_sec", val = "2", desc = "RPA单次操作间隔(秒)" },
                new { cat = "rpa", key = "pdd_query_delay_sec", val = "5", desc = "拼多多每单查询间隔(秒)" },
                new { cat = "rpa", key = "rpa_timeout_sec", val = "30", desc = "RPA单次操作超时(秒)" },
                new { cat = "rpa", key = "max_retries", val = "3", desc = "RPA失败最大重试次数" },
                new { cat = "rpa", key = "browser_type", val = "Chrome", desc = "RPA浏览器类型" },
                new { cat = "threshold", key = "logistics_stall_days", val = "3", desc = "物流停滞天数(标红旗)" },
                new { cat = "threshold", key = "green_flag_alert_days", val = "5", desc = "绿旗超期提醒天数" },
                new { cat = "threshold", key = "sync_interval_min", val = "5", desc = "快递助手同步间隔(分钟)" }
            };

            foreach (var c in configs)
            {
                conn.Execute(
                    "INSERT INTO system_config (category, config_key, config_value, config_desc) VALUES (@cat, @key, @val, @desc)",
                    c);
            }
        }

        var kwCount = conn.ExecuteScalar<int>("SELECT COUNT(*) FROM logistics_keywords");
        if (kwCount == 0)
        {
            var kws = new[] { "已发货", "已揽收", "运输中", "派件中", "正在派送", "已到达", "出库", "派送员", "预计明日送达", "即将送达", "已放入快递柜", "已签收" };
            for (int i = 0; i < kws.Length; i++)
            {
                conn.Execute(
                    "INSERT INTO logistics_keywords (keyword, meaning, sort_order) VALUES (@k, @m, @s)",
                    new { k = kws[i], m = $"物流状态:{kws[i]}", s = i });
            }
        }
    }
}
