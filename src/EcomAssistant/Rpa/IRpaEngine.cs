using EcomAssistant.Data.Models;

namespace EcomAssistant.Rpa;

/// <summary>
/// RPA 引擎基础接口
/// </summary>
public interface IRpaEngine : IDisposable
{
    /// <summary>是否已初始化</summary>
    bool IsInitialized { get; }

    /// <summary>初始化浏览器</summary>
    Task InitAsync(RpaConfig config);

    /// <summary>确保已登录（未登录则弹窗提示）</summary>
    Task EnsureLoginAsync();
}

/// <summary>
/// 快递助手 RPA 接口（订单同步 + 旗子操作）
/// </summary>
public interface IKuaidiHelperRpa : IRpaEngine
{
    /// <summary>按旗子颜色读取订单列表</summary>
    Task<List<SyncedOrder>> GetOrdersByFlagAsync(string flag, int storeId, int maxCount = 100);

    /// <summary>读取所有订单（用于全量同步），可选逐页处理回调</summary>
    Task<List<SyncedOrder>> GetAllOrdersAsync(int storeId, int maxCount = 200, 
        Func<List<SyncedOrder>, Task<bool>>? onPageProcessed = null);

    /// <summary>修改指定订单的旗子颜色（从订单列表页开始，跨页搜索）</summary>
    Task<bool> SetFlagAsync(string taobaoOrderNo, string targetFlag);

    /// <summary>在当前已加载页面直接改旗（不导航，逐页批量处理用）</summary>
    Task<bool> SetFlagOnCurrentPage(string taobaoOrderNo, string targetFlag);
    /// <summary>切换店铺</summary>
    Task SwitchStoreAsync(string storeName);
}

/// <summary>
/// 拼多多买家版 RPA 接口（物流查询）
/// </summary>
public interface IPinduoduoRpa : IPurchaseRpa
{
}

/// <summary>
/// 淘宝买家版 RPA 接口（物流查询）
/// </summary>
public interface ITaobaoRpa : IPurchaseRpa
{
}
