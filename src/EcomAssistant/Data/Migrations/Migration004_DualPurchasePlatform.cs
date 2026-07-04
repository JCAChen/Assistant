using System.Data;
using Dapper;

namespace EcomAssistant.Data.Migrations;

/// <summary>
/// 迁移 004：双采购平台支持 — 新增 purchase_platform 列 + 平台 URL 配置 + 淘宝 RPA 配置
/// </summary>
public static class Migration004_DualPurchasePlatform
{
    public static void Run(IDbConnection conn)
    {
        // 1. synced_orders 表新增 purchase_platform 列
        AddColumnIfNotExists(conn, "synced_orders", "purchase_platform",
            "TEXT DEFAULT 'pinduoduo'");  // 兼容旧数据默认拼多多

        // 2. rpa_logs.target 字段扩展：支持 taobao 值（已有字段，无需改表）

        // 3. 种子配置：平台 URL
        SeedPlatformConfig(conn);
    }

    private static void AddColumnIfNotExists(IDbConnection conn, string table, string column, string typeDef)
    {
        var exists = $@"
            SELECT COUNT(*) FROM pragma_table_info('{table}')
            WHERE name='{column}'";
        if (conn.ExecuteScalar<int>(exists) == 0)
        {
            conn.Execute($"ALTER TABLE {table} ADD COLUMN {column} {typeDef};");
        }
    }

    private static void SeedPlatformConfig(IDbConnection conn)
    {
        var seeds = new (string Key, string Value, string Desc)[]
        {
            // 拼多多
            ("pinduoduo_orders_url", "https://mobile.yangkeduo.com/orders.html",
                "拼多多买家订单页URL"),
            // 淘宝
            ("taobao_orders_url", "https://buyertrade.taobao.com/trade/itemlist/list_bought_items.htm",
                "淘宝已买到的宝贝-订单列表页URL"),
            // 默认采购平台（用于没有明确标记的订单）
            ("default_purchase_platform", "pinduoduo",
                "默认采购平台: pinduoduo / taobao"),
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
