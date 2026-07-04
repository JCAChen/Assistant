using Dapper;
using EcomAssistant.Data;
using EcomAssistant.Data.Models;

namespace EcomAssistant.Services;

public class CategoryService
{
    private readonly Database _db;

    public CategoryService(Database db) => _db = db;

    public List<Category> GetCategories(int storeId)
    {
        using var conn = _db.CreateConnection();
        return conn.Query<Category>(
            "SELECT * FROM categories WHERE store_id = @s ORDER BY parent_id, sort_order",
            new { s = storeId }).ToList();
    }

    public List<Category> GetRootCategories(int storeId)
    {
        using var conn = _db.CreateConnection();
        return conn.Query<Category>(
            "SELECT * FROM categories WHERE store_id = @s AND parent_id = 0 ORDER BY sort_order",
            new { s = storeId }).ToList();
    }

    public List<Category> GetChildren(int storeId, int parentId)
    {
        using var conn = _db.CreateConnection();
        return conn.Query<Category>(
            "SELECT * FROM categories WHERE store_id = @s AND parent_id = @p ORDER BY sort_order",
            new { s = storeId, p = parentId }).ToList();
    }

    public Category AddCategory(Category cat)
    {
        using var conn = _db.CreateConnection();
        cat.Id = conn.ExecuteScalar<int>(
            @"INSERT INTO categories (store_id, parent_id, name, sort_order, price)
              VALUES (@StoreId, @ParentId, @Name, @SortOrder, @Price);
              SELECT last_insert_rowid();", cat);
        return cat;
    }

    public void UpdateCategory(Category cat)
    {
        using var conn = _db.CreateConnection();
        conn.Execute(
            @"UPDATE categories SET name=@Name, sort_order=@SortOrder,
              price=@Price WHERE id=@Id", cat);
    }

    public void DeleteCategory(int id)
    {
        using var conn = _db.CreateConnection();
        conn.Execute("UPDATE product_links SET category_id = NULL WHERE category_id = @i", new { i = id });
        conn.Execute("DELETE FROM categories WHERE id = @i OR parent_id = @i", new { i = id });
    }

    public Category? GetCategory(int id)
    {
        using var conn = _db.CreateConnection();
        return conn.QueryFirstOrDefault<Category>("SELECT * FROM categories WHERE id = @i", new { i = id });
    }
}
