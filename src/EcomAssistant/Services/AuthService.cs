using Dapper;
using EcomAssistant.Common;
using EcomAssistant.Data;
using EcomAssistant.Data.Models;

namespace EcomAssistant.Services;

public class AuthService
{
    private readonly Database _db;

    public AuthService(Database db) => _db = db;

    public System.Data.IDbConnection GetConnection() => _db.CreateConnection();

    public User? CurrentUser { get; private set; }
    public Store? CurrentStore { get; private set; }
    public bool IsLoggedIn => CurrentUser != null;

    public bool Login(string username, string password)
    {
        using var conn = _db.CreateConnection();
        var user = conn.QueryFirstOrDefault<User>(
            "SELECT * FROM users WHERE username = @u", new { u = username });

        if (user == null || !BCrypt.Net.BCrypt.Verify(password, user.Password))
            return false;

        CurrentUser = user;
        return true;
    }

    public List<Store> GetUserStores()
    {
        if (CurrentUser == null) return new();
        using var conn = _db.CreateConnection();
        return conn.Query<Store>(
            @"SELECT s.* FROM stores s
              INNER JOIN user_stores us ON s.id = us.store_id
              WHERE us.user_id = @uid AND s.status = 1
              ORDER BY s.sort_order",
            new { uid = CurrentUser.Id }).ToList();
    }

    public void SwitchStore(Store store)
    {
        CurrentStore = store;
    }

    public List<Store> GetAllStores()
    {
        using var conn = _db.CreateConnection();
        return conn.Query<Store>(
            "SELECT * FROM stores ORDER BY sort_order").ToList();
    }

    public void AddStore(Store store)
    {
        using var conn = _db.CreateConnection();
        var id = conn.ExecuteScalar<int>(
            @"INSERT INTO stores (name, taobao_nick, remark, sort_order, status)
              VALUES (@Name, @TaobaoNick, @Remark, @SortOrder, @Status);
              SELECT last_insert_rowid();", store);
        store.Id = id;
    }

    public void UpdateStore(Store store)
    {
        using var conn = _db.CreateConnection();
        conn.Execute(
            @"UPDATE stores SET name=@Name, taobao_nick=@TaobaoNick,
              remark=@Remark, sort_order=@SortOrder, status=@Status
              WHERE id=@Id", store);
    }

    public void BindUserToStore(int userId, int storeId)
    {
        using var conn = _db.CreateConnection();
        conn.Execute(
            "INSERT OR IGNORE INTO user_stores (user_id, store_id) VALUES (@u, @s)",
            new { u = userId, s = storeId });
    }

    public void UnbindUserFromStore(int userId, int storeId)
    {
        using var conn = _db.CreateConnection();
        conn.Execute(
            "DELETE FROM user_stores WHERE user_id=@u AND store_id=@s",
            new { u = userId, s = storeId });
    }

    public bool ChangePassword(string username, string oldPwd, string newPwd)
    {
        using var conn = _db.CreateConnection();
        var user = conn.QueryFirstOrDefault<User>(
            "SELECT * FROM users WHERE username = @u", new { u = username });
        if (user == null || !BCrypt.Net.BCrypt.Verify(oldPwd, user.Password))
            return false;

        var hash = BCrypt.Net.BCrypt.HashPassword(newPwd);
        conn.Execute("UPDATE users SET password = @p WHERE id = @i",
            new { p = hash, i = user.Id });
        return true;
    }
}
