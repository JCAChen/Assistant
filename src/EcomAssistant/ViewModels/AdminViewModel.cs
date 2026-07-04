using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Dapper;
using EcomAssistant.Data.Models;
using EcomAssistant.Services;

namespace EcomAssistant.ViewModels;

public class AdminViewModel : ViewModelBase
{
    private readonly AuthService _auth;
    private readonly RpaTimerService _rpaTimer;

    // ===== 店铺管理 =====
    private ObservableCollection<Store> _stores = new();
    private Store? _selectedStore;
    private string _newStoreName = string.Empty;
    private string _newStoreNick = string.Empty;
    private string _newStoreRemark = string.Empty;

    public ObservableCollection<Store> Stores { get => _stores; set => SetProperty(ref _stores, value); }
    public Store? SelectedStore { get => _selectedStore; set => SetProperty(ref _selectedStore, value); }
    public string NewStoreName { get => _newStoreName; set => SetProperty(ref _newStoreName, value); }
    public string NewStoreNick { get => _newStoreNick; set => SetProperty(ref _newStoreNick, value); }
    public string NewStoreRemark { get => _newStoreRemark; set => SetProperty(ref _newStoreRemark, value); }

    // ===== 用户管理 =====
    private ObservableCollection<User> _users = new();
    private User? _selectedUser;
    private string _newUsername = string.Empty;
    private string _newPassword = string.Empty;

    public ObservableCollection<User> Users { get => _users; set => SetProperty(ref _users, value); }
    public User? SelectedUser { get => _selectedUser; set => SetSelectedUser(value); }
    public string NewUsername { get => _newUsername; set => SetProperty(ref _newUsername, value); }
    public string NewPassword { get => _newPassword; set => SetProperty(ref _newPassword, value); }

    // ===== 用户-店铺绑定 =====
    private ObservableCollection<Store> _availableStores = new();
    private ObservableCollection<Store> _boundStores = new();

    public ObservableCollection<Store> AvailableStores { get => _availableStores; set => SetProperty(ref _availableStores, value); }
    public ObservableCollection<Store> BoundStores { get => _boundStores; set => SetProperty(ref _boundStores, value); }

    // ===== 消息 =====
    private string _message = string.Empty;
    public string Message { get => _message; set => SetProperty(ref _message, value); }

    // ===== RPA 控制 =====
    public int StoreId { get; set; }

    private string _rpaStatus = "未启动";
    public string RpaStatus { get => _rpaStatus; set => SetProperty(ref _rpaStatus, value); }

    private string _rpaLog = string.Empty;
    public string RpaLog { get => _rpaLog; set => SetProperty(ref _rpaLog, value); }

    private bool _isRpaRunning;
    public bool IsRpaRunning { get => _isRpaRunning; set => SetProperty(ref _isRpaRunning, value); }

    // ===== 命令 =====
    public ICommand AddStoreCommand { get; }
    public ICommand UpdateStoreCommand { get; }
    public ICommand DeleteStoreCommand { get; }
    public ICommand AddUserCommand { get; }
    public ICommand ResetPasswordCommand { get; }
    public ICommand DeleteUserCommand { get; }
    public ICommand BindStoreCommand { get; }
    public ICommand UnbindStoreCommand { get; }
    public ICommand RefreshUsersCommand { get; }

    // RPA 命令
    public ICommand StartRpaCommand { get; }
    public ICommand StopRpaCommand { get; }
    public ICommand GreenFlagCommand { get; }
    public ICommand LogisticsCommand { get; }

    private Func<string>? _getPassword;

    public AdminViewModel(AuthService auth, RpaTimerService rpaTimer)
    {
        _auth = auth;
        _rpaTimer = rpaTimer;

        AddStoreCommand = new RelayCommand(ExecuteAddStore);
        UpdateStoreCommand = new RelayCommand(ExecuteUpdateStore);
        DeleteStoreCommand = new RelayCommand(ExecuteDeleteStore);
        AddUserCommand = new RelayCommand(ExecuteAddUser);
        ResetPasswordCommand = new RelayCommand(ExecuteResetPassword);
        DeleteUserCommand = new RelayCommand(ExecuteDeleteUser);
        BindStoreCommand = new RelayCommand(ExecuteBindStore);
        UnbindStoreCommand = new RelayCommand(ExecuteUnbindStore);
        RefreshUsersCommand = new RelayCommand(LoadAll);

        // RPA 命令
        StartRpaCommand = new RelayCommand(async _ => await StartRpa());
        StopRpaCommand = new RelayCommand(async _ => await StopRpa());
        GreenFlagCommand = new RelayCommand(async _ => await RunGreenFlag());
        LogisticsCommand = new RelayCommand(async _ => await RunLogistics());

        // 订阅 RPA 状态
        _rpaTimer.StatusChanged += status =>
            Application.Current.Dispatcher.Invoke(() => RpaStatus = status);
        _rpaTimer.LogMessage += msg =>
            Application.Current.Dispatcher.Invoke(() => AppendLog(msg));
        _rpaTimer.PropertyChanged += () =>
            Application.Current.Dispatcher.Invoke(() =>
                IsRpaRunning = _rpaTimer.IsGreenFlagRunning || _rpaTimer.IsLogisticsRunning);

        LoadAll();
    }

    private void AppendLog(string msg)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss");
        var line = $"[{timestamp}] {msg}";
        RpaLog = string.IsNullOrEmpty(RpaLog) ? line : RpaLog + "\n" + line;

        var lines = RpaLog.Split('\n');
        if (lines.Length > 100)
            RpaLog = string.Join("\n", lines.Skip(lines.Length - 100));
    }

    private async Task StartRpa()
    {
        if (StoreId == 0) { AppendLog("请先在主界面选择店铺"); return; }
        try
        {
            AppendLog("🚀 正在初始化 RPA 引擎...");
            await _rpaTimer.InitializeAsync(StoreId);
            AppendLog("✅ RPA 就绪，可执行改绿旗/物流追踪");
        }
        catch (Exception ex) { AppendLog($"❌ 初始化失败: {ex.Message}"); }
    }

    private async Task StopRpa()
    {
        try
        {
            await _rpaTimer.ShutdownAsync();
            AppendLog("RPA 已停止");
        }
        catch (Exception ex) { AppendLog($"停止失败: {ex.Message}"); }
    }

    private async Task RunGreenFlag()
    {
        if (StoreId == 0) { AppendLog("请先在主界面选择店铺"); return; }
        var count = await _rpaTimer.RunGreenFlagAsync(StoreId);
        AppendLog($"🚩 改绿旗: {count} 单");
    }

    private async Task RunLogistics()
    {
        if (StoreId == 0) { AppendLog("请先在主界面选择店铺"); return; }
        var count = await _rpaTimer.RunLogisticsAsync(StoreId);
        AppendLog($"📦 物流追踪: {count} 单");
    }

    public void SetPasswordGetter(Func<string> getter) => _getPassword = getter;

    public void LoadAll()
    {
        LoadStores();
        LoadUsers();
    }

    #region 店铺管理

    private void LoadStores()
    {
        var list = _auth.GetAllStores();
        Stores = new ObservableCollection<Store>(list);
    }

    private void ExecuteAddStore(object? _)
    {
        if (string.IsNullOrWhiteSpace(NewStoreName))
        {
            Message = "请输入店铺名称";
            return;
        }

        var store = new Store
        {
            Name = NewStoreName.Trim(),
            TaobaoNick = NewStoreNick?.Trim(),
            Remark = NewStoreRemark?.Trim(),
            SortOrder = Stores.Count,
            Status = 1
        };

        try
        {
            _auth.AddStore(store);
            Message = $"店铺「{store.Name}」创建成功";
            NewStoreName = string.Empty;
            NewStoreNick = string.Empty;
            NewStoreRemark = string.Empty;
            LoadStores();
        }
        catch (Exception ex)
        {
            Message = $"创建失败: {ex.Message}";
        }
    }

    private void ExecuteUpdateStore(object? _)
    {
        if (SelectedStore == null) return;
        try
        {
            _auth.UpdateStore(SelectedStore);
            Message = $"店铺「{SelectedStore.Name}」已更新";
            LoadStores();
        }
        catch (Exception ex)
        {
            Message = $"更新失败: {ex.Message}";
        }
    }

    private void ExecuteDeleteStore(object? _)
    {
        if (SelectedStore == null) return;

        if (MessageBox.Show(
                $"确定删除店铺「{SelectedStore.Name}」？\n此操作不可撤销。",
                "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try
        {
            using var conn = _auth.GetConnection();
            conn.Execute("DELETE FROM user_stores WHERE store_id = @s",
                new { s = SelectedStore.Id });
            conn.Execute("DELETE FROM stores WHERE id=@i",
                new { i = SelectedStore.Id });
            Message = $"店铺「{SelectedStore.Name}」已删除";
            SelectedStore = null;
            LoadStores();
        }
        catch (Exception ex)
        {
            Message = $"删除失败: {ex.Message}";
        }
    }

    #endregion

    #region 用户管理

    private void LoadUsers()
    {
        using var conn = _auth.GetConnection();
        var list = conn.Query<User>("SELECT * FROM users ORDER BY id").ToList();
        Users = new ObservableCollection<User>(list);
    }

    private void SetSelectedUser(User? value)
    {
        if (!SetProperty(ref _selectedUser, value)) return;

        if (value != null)
        {
            LoadUserBindings(value.Id);
        }
        else
        {
            AvailableStores = new();
            BoundStores = new();
        }
    }

    private void LoadUserBindings(int userId)
    {
        var all = _auth.GetAllStores().ToDictionary(s => s.Id);

        using var conn = _auth.GetConnection();
        var boundIds = conn.Query<int>(
            "SELECT store_id FROM user_stores WHERE user_id = @u",
            new { u = userId }).ToHashSet();

        BoundStores = new ObservableCollection<Store>(
            boundIds.Select(id => all[id]));
        AvailableStores = new ObservableCollection<Store>(
            all.Where(kvp => !boundIds.Contains(kvp.Key)).Select(kvp => kvp.Value));
    }

    private void ExecuteAddUser(object? _)
    {
        if (string.IsNullOrWhiteSpace(NewUsername))
        {
            Message = "请输入用户名";
            return;
        }
        var pwd = _getPassword?.Invoke() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(pwd) || pwd.Length < 4)
        {
            Message = "密码至少4位";
            return;
        }

        try
        {
            using var conn = _auth.GetConnection();
            var exists = conn.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM users WHERE username = @u",
                new { u = NewUsername.Trim() });
            if (exists > 0)
            {
                Message = $"用户名「{NewUsername.Trim()}」已被占用";
                return;
            }

            var hash = BCrypt.Net.BCrypt.HashPassword(pwd);
            conn.Execute(
                "INSERT INTO users (username, password, role) VALUES (@u, @p, @r)",
                new { u = NewUsername.Trim(), p = hash, r = "operator" });

            Message = $"运营人员「{NewUsername.Trim()}」已创建";
            NewUsername = string.Empty;
            LoadUsers();
        }
        catch (Exception ex)
        {
            Message = $"创建失败: {ex.Message}";
        }
    }

    private void ExecuteResetPassword(object? _)
    {
        if (SelectedUser == null) return;

        if (MessageBox.Show(
                $"确定重置用户「{SelectedUser.Username}」的密码为 123456？",
                "确认重置", MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        try
        {
            var hash = BCrypt.Net.BCrypt.HashPassword("123456");
            using var conn = _auth.GetConnection();
            conn.Execute("UPDATE users SET password = @p WHERE id = @i",
                new { p = hash, i = SelectedUser.Id });
            Message = $"密码已重置为 123456";
        }
        catch (Exception ex)
        {
            Message = $"重置失败: {ex.Message}";
        }
    }

    private void ExecuteDeleteUser(object? _)
    {
        if (SelectedUser == null || SelectedUser.Username == "admin")
        {
            if (SelectedUser != null && SelectedUser.Username == "admin")
                Message = "不能删除管理员账号";
            return;
        }

        if (MessageBox.Show(
                $"确定删除用户「{SelectedUser.Username}」？\n此操作不可撤销。",
                "确认删除", MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        try
        {
            using var conn = _auth.GetConnection();
            conn.Execute("DELETE FROM user_stores WHERE user_id = @u",
                new { u = SelectedUser.Id });
            conn.Execute("DELETE FROM users WHERE id = @i",
                new { i = SelectedUser.Id });
            Message = $"用户「{SelectedUser.Username}」已删除";
            SelectedUser = null;
            LoadUsers();
        }
        catch (Exception ex)
        {
            Message = $"删除失败: {ex.Message}";
        }
    }

    #endregion

    #region 用户-店铺绑定

    private void ExecuteBindStore(object? _)
    {
        if (SelectedUser == null) return;
        var selected = AvailableStores.FirstOrDefault();
        if (selected == null) return;

        _auth.BindUserToStore(SelectedUser.Id, selected.Id);
        LoadUserBindings(SelectedUser.Id);
        Message = $"已将店铺「{selected.Name}」分配给「{SelectedUser.Username}」";
    }

    private void ExecuteUnbindStore(object? _)
    {
        if (SelectedUser == null) return;
        var selected = BoundStores.FirstOrDefault();
        if (selected == null) return;

        _auth.UnbindUserFromStore(SelectedUser.Id, selected.Id);
        LoadUserBindings(SelectedUser.Id);
        Message = $"已取消「{SelectedUser.Username}」对店铺「{selected.Name}」的访问权限";
    }

    #endregion
}
