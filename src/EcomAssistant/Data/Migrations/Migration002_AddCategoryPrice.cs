using System.Data;
using Dapper;

namespace EcomAssistant.Data.Migrations;

/// <summary>
/// 品类控价从区间(price_min/price_max)改为单一数值(price)
/// 兼容旧数据库：添加price列并从price_min复制数据
/// </summary>
public static class Migration002_AddCategoryPrice
{
    public static void Run(IDbConnection conn)
    {
        // 检查 price 列是否已存在
        var hasPrice = false;
        try
        {
            conn.ExecuteScalar<int>("SELECT price FROM categories LIMIT 0");
            hasPrice = true;
        }
        catch { }

        if (!hasPrice)
        {
            conn.Execute("ALTER TABLE categories ADD COLUMN price REAL");

            // 从 price_min 复制数据到 price
            conn.Execute("UPDATE categories SET price = price_min WHERE price_min IS NOT NULL");
        }
    }
}
