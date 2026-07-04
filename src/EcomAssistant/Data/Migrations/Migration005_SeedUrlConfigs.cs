using System.Data;
using Dapper;

namespace EcomAssistant.Data.Migrations;

/// <summary>
/// 确保 URL 配置项存在（修复旧 DB 缺少 pdd_order_url / taobao_order_url 的问题）
/// </summary>
public static class Migration005_SeedUrlConfigs
{
    public static void Run(IDbConnection conn)
    {
        var seeds = new (string Key, string Value, string Desc)[]
        {
            ("kuaidi_url", "", "快递助手网页版地址"),
            ("pdd_order_url", "https://mobile.yangkeduo.com/orders.html", "拼多多订单查询页地址"),
            ("taobao_order_url", "https://buyertrade.taobao.com/trade/itemlist/list_bought_items.htm", "淘宝已买到的宝贝页地址"),
        };

        foreach (var (key, value, desc) in seeds)
        {
            var exists = conn.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM system_config WHERE category='url' AND config_key=@k",
                new { k = key });
            if (exists == 0)
            {
                conn.Execute(@"
                    INSERT INTO system_config (category, config_key, config_value, config_desc)
                    VALUES ('url', @Key, @Value, @Desc)",
                    new { Key = key, Value = value, Desc = desc });
            }
        }
    }
}
