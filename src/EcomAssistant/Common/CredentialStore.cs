using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EcomAssistant.Common;

/// <summary>
/// 使用 Windows DPAPI 加密存储多账号登录凭证
/// 存储所有登录过的账号，可选择记住密码
/// </summary>
public static class CredentialStore
{
    private static readonly string CredFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EcomAssistant", "login.dat");

    public class AccountEntry
    {
        public string Username { get; set; } = string.Empty;
        public string EncryptedPassword { get; set; } = string.Empty;
    }

    private class StoreData
    {
        public List<AccountEntry> Accounts { get; set; } = new();
        public string LastUsername { get; set; } = string.Empty;
    }

    /// <summary>
    /// 获取所有已保存的账号列表（username, 解密后的密码或null）
    /// 按最近使用排序
    /// </summary>
    public static List<(string Username, string? Password)> GetAccounts()
    {
        var data = LoadStore();
        return data.Accounts
            .Select(a =>
            {
                string? password = null;
                if (!string.IsNullOrEmpty(a.EncryptedPassword))
                {
                    try
                    {
                        password = Encoding.UTF8.GetString(
                            ProtectedData.Unprotect(
                                Convert.FromBase64String(a.EncryptedPassword),
                                null, DataProtectionScope.CurrentUser));
                    }
                    catch { /* 解密失败则密码为 null */ }
                }
                return (a.Username, password);
            })
            .ToList();
    }

    /// <summary>
    /// 保存账号。password 为 null 时只记住账号不记住密码。
    /// </summary>
    public static void SaveAccount(string username, string? password)
    {
        var data = LoadStore();
        var existing = data.Accounts.FirstOrDefault(a => a.Username == username);
        if (existing != null)
            data.Accounts.Remove(existing);

        var entry = new AccountEntry { Username = username };
        if (!string.IsNullOrEmpty(password))
        {
            entry.EncryptedPassword = Convert.ToBase64String(
                ProtectedData.Protect(
                    Encoding.UTF8.GetBytes(password),
                    null, DataProtectionScope.CurrentUser));
        }
        data.Accounts.Insert(0, entry); // 最近使用的排最前
        if (data.Accounts.Count > 20)
            data.Accounts = data.Accounts.Take(20).ToList();
        data.LastUsername = username;

        SaveStore(data);
    }

    /// <summary>
    /// 获取上次登录的账号名
    /// </summary>
    public static string? GetLastUsername() => LoadStore().LastUsername;

    /// <summary>
    /// 删除指定账号的凭证
    /// </summary>
    public static void RemoveAccount(string username)
    {
        var data = LoadStore();
        data.Accounts.RemoveAll(a => a.Username == username);
        if (data.LastUsername == username)
            data.LastUsername = data.Accounts.FirstOrDefault()?.Username ?? "";
        SaveStore(data);
    }

    private static StoreData LoadStore()
    {
        if (!File.Exists(CredFilePath))
            return new StoreData();
        try
        {
            var json = File.ReadAllText(CredFilePath);
            return JsonSerializer.Deserialize<StoreData>(json) ?? new StoreData();
        }
        catch
        {
            return new StoreData();
        }
    }

    private static void SaveStore(StoreData data)
    {
        var dir = Path.GetDirectoryName(CredFilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(CredFilePath, JsonSerializer.Serialize(data));
    }
}
