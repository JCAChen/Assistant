using Dapper;
using EcomAssistant.Common;
using EcomAssistant.Data;
using EcomAssistant.Data.Models;

namespace EcomAssistant.Services;

public class LinkService
{
    private readonly Database _db;

    public LinkService(Database db) => _db = db;

    public class ImportResult
    {
        public int Total { get; set; }
        public int New { get; set; }
        public int Duplicate { get; set; }
        public int Invalid { get; set; }
        public List<ProductLink> NewLinks { get; set; } = new();
        public List<(string Url, string Reason)> Issues { get; set; } = new();
    }

    public ImportResult ImportLinks(string rawText, int storeId, string source, string operatorName, int? categoryId = null)
    {
        var lines = rawText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        var result = new ImportResult { Total = lines.Count };
        var newLinks = new List<ProductLink>();

        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();

        foreach (var line in lines)
        {
            if (!line.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                result.Invalid++;
                result.Issues.Add((line, "不是有效的URL"));
                continue;
            }

            var std = UrlHelper.Standardize(line);
            var md5 = UrlHelper.ComputeMd5(std);
            var platform = UrlHelper.DetectPlatform(line);
            var productId = UrlHelper.ExtractProductId(line, platform);

            if (string.IsNullOrEmpty(platform))
            {
                result.Invalid++;
                result.Issues.Add((line, "无法识别平台"));
                continue;
            }

            var exists = conn.QueryFirstOrDefault<ProductLink>(
                "SELECT * FROM product_links WHERE store_id = @s AND url_md5 = @m",
                new { s = storeId, m = md5 }, tx);

            if (exists != null)
            {
                result.Duplicate++;
                result.Issues.Add((line, $"已存在({exists.StatusDisplay})"));
                continue;
            }

            var link = new ProductLink
            {
                StoreId = storeId,
                UrlRaw = line,
                UrlStd = std,
                UrlMd5 = md5,
                Platform = platform,
                ProductId = productId,
                CategoryId = categoryId,
                Status = Constants.Status.Pending,
                Source = source,
                Operator = operatorName,
                CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            };

            link.Id = conn.ExecuteScalar<int>(
                @"INSERT INTO product_links
                  (store_id, url_raw, url_std, url_md5, platform, product_id, category_id, status, source, operator, created_at)
                  VALUES (@StoreId, @UrlRaw, @UrlStd, @UrlMd5, @Platform, @ProductId, @CategoryId, @Status, @Source, @Operator, @CreatedAt);
                  SELECT last_insert_rowid();", link, tx);

            newLinks.Add(link);
            result.New++;
        }

        tx.Commit();
        result.NewLinks = newLinks;
        return result;
    }

    public List<ProductLink> GetLinks(int storeId, int? status = null, int? categoryId = null,
        string? dateFrom = null, string? dateTo = null, int page = 1, int pageSize = 50)
    {
        using var conn = _db.CreateConnection();
        var sql = @"SELECT pl.*, c.name as CategoryName,
                    COALESCE(c.price_min || '~' || c.price_max || '元', '') as PriceRange
                    FROM product_links pl
                    LEFT JOIN categories c ON pl.category_id = c.id
                    WHERE pl.store_id = @storeId";

        var param = new DynamicParameters();
        param.Add("storeId", storeId);

        if (status.HasValue)
        {
            sql += " AND pl.status = @status";
            param.Add("status", status.Value);
        }
        if (categoryId.HasValue)
        {
            sql += " AND pl.category_id = @catId";
            param.Add("catId", categoryId.Value);
        }
        if (!string.IsNullOrEmpty(dateFrom))
        {
            sql += " AND pl.created_at >= @from";
            param.Add("from", dateFrom);
        }
        if (!string.IsNullOrEmpty(dateTo))
        {
            sql += " AND pl.created_at <= @to";
            param.Add("to", dateTo + " 23:59:59");
        }

        sql += " ORDER BY pl.created_at DESC LIMIT @limit OFFSET @offset";
        param.Add("limit", pageSize);
        param.Add("offset", (page - 1) * pageSize);

        return conn.Query<ProductLink>(sql, param).ToList();
    }

    public int GetLinkCount(int storeId, int? status = null, int? categoryId = null,
        string? dateFrom = null, string? dateTo = null)
    {
        using var conn = _db.CreateConnection();
        var sql = "SELECT COUNT(*) FROM product_links WHERE store_id = @storeId";
        var param = new DynamicParameters();
        param.Add("storeId", storeId);

        if (status.HasValue)
        {
            sql += " AND status = @status";
            param.Add("status", status.Value);
        }
        if (categoryId.HasValue)
        {
            sql += " AND category_id = @catId";
            param.Add("catId", categoryId.Value);
        }
        if (!string.IsNullOrEmpty(dateFrom))
        {
            sql += " AND created_at >= @from";
            param.Add("from", dateFrom);
        }
        if (!string.IsNullOrEmpty(dateTo))
        {
            sql += " AND created_at <= @to";
            param.Add("to", dateTo + " 23:59:59");
        }

        return conn.ExecuteScalar<int>(sql, param);
    }

    public void BatchUpdateStatus(List<int> ids, int newStatus, string listedAt = "")
    {
        using var conn = _db.CreateConnection();
        var sql = newStatus == Constants.Status.Listed
            ? "UPDATE product_links SET status = @s, listed_at = @la WHERE id IN @ids"
            : "UPDATE product_links SET status = @s WHERE id IN @ids";

        var param = new DynamicParameters();
        param.Add("s", newStatus);
        param.Add("ids", ids);
        if (newStatus == Constants.Status.Listed)
            param.Add("la", string.IsNullOrEmpty(listedAt) ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") : listedAt);

        conn.Execute(sql, param);
    }

    public void UpdateCategory(int linkId, int categoryId)
    {
        using var conn = _db.CreateConnection();
        conn.Execute("UPDATE product_links SET category_id = @c WHERE id = @i",
            new { c = categoryId, i = linkId });
    }

    public int BatchDelete(List<int> ids)
    {
        using var conn = _db.CreateConnection();
        return conn.Execute("DELETE FROM product_links WHERE id IN @ids", new { ids });
    }
}
