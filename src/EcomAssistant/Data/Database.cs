using System.Data;
using System.Data.SQLite;
using System.IO;
using Dapper;

namespace EcomAssistant.Data;

public class Database
{
    private readonly string _connectionString;

    public Database(string dbPath = "ecomassistant.db")
    {
        if (!Path.IsPathRooted(dbPath))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appDir = Path.Combine(appData, "EcomAssistant");
            Directory.CreateDirectory(appDir);
            dbPath = Path.Combine(appDir, dbPath);
        }
        _connectionString = $"Data Source={dbPath};Version=3;Foreign Keys=ON;";
    }

    public IDbConnection CreateConnection()
    {
        var conn = new SQLiteConnection(_connectionString);
        conn.Open();
        conn.Execute("PRAGMA journal_mode=WAL;");
        conn.Execute("PRAGMA foreign_keys=ON;");
        return conn;
    }

    public void Initialize()
    {
        using var conn = CreateConnection();
        Migrations.InitialMigration.Run(conn);
        Migrations.Migration002_AddCategoryPrice.Run(conn);
        Migrations.Migration003_SyncedOrders.Run(conn);
        Migrations.Migration004_DualPurchasePlatform.Run(conn);
        Migrations.Migration005_SeedUrlConfigs.Run(conn);
    }
}
