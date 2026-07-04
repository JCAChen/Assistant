using Dapper;
using EcomAssistant.Data;
using EcomAssistant.Data.Models;

namespace EcomAssistant.Services;

public class ConfigService
{
    private readonly Database _db;
    private readonly Dictionary<string, string> _cache = new();

    public ConfigService(Database db)
    {
        _db = db;
        Reload();
    }

    public void Reload()
    {
        _cache.Clear();
        using var conn = _db.CreateConnection();
        var configs = conn.Query<SystemConfig>(
            "SELECT * FROM system_config WHERE is_active = 1").ToList();
        foreach (var c in configs)
        {
            _cache[$"{c.Category}.{c.ConfigKey}"] = c.ConfigValue ?? "";
        }
    }

    public string Get(string category, string key, string defaultValue = "")
    {
        return _cache.TryGetValue($"{category}.{key}", out var val) ? val : defaultValue;
    }

    public int GetInt(string category, string key, int defaultValue = 0)
    {
        var val = Get(category, key);
        return int.TryParse(val, out var result) ? result : defaultValue;
    }

    public List<SystemConfig> GetByCategory(string category)
    {
        using var conn = _db.CreateConnection();
        return conn.Query<SystemConfig>(
            "SELECT * FROM system_config WHERE category = @c ORDER BY sort_order",
            new { c = category }).ToList();
    }

    public void Set(string category, string key, string value)
    {
        using var conn = _db.CreateConnection();
        conn.Execute(
            @"INSERT INTO system_config (category, config_key, config_value, updated_at)
              VALUES (@c, @k, @v, datetime('now','localtime'))
              ON CONFLICT(category, config_key) DO UPDATE SET
              config_value=@v, updated_at=datetime('now','localtime')",
            new { c = category, k = key, v = value });
        _cache[$"{category}.{key}"] = value;
    }

    public List<LogisticsKeyword> GetKeywords()
    {
        using var conn = _db.CreateConnection();
        return conn.Query<LogisticsKeyword>(
            "SELECT * FROM logistics_keywords WHERE is_active = 1 ORDER BY sort_order").ToList();
    }

    public void AddKeyword(string keyword, string meaning)
    {
        using var conn = _db.CreateConnection();
        conn.Execute(
            "INSERT INTO logistics_keywords (keyword, meaning, sort_order) VALUES (@k, @m, (SELECT COALESCE(MAX(sort_order),0)+1 FROM logistics_keywords))",
            new { k = keyword, m = meaning });
    }

    public void ToggleKeyword(int id, bool active)
    {
        using var conn = _db.CreateConnection();
        conn.Execute("UPDATE logistics_keywords SET is_active = @a WHERE id = @i",
            new { a = active ? 1 : 0, i = id });
    }

    public void DeleteKeyword(int id)
    {
        using var conn = _db.CreateConnection();
        conn.Execute("DELETE FROM logistics_keywords WHERE id = @i", new { i = id });
    }
}
