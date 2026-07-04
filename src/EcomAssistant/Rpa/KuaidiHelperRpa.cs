using System.IO;
using EcomAssistant.Data.Models;
using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;
using Serilog;

namespace EcomAssistant.Rpa;

/// <summary>
/// 快递助手 Selenium RPA — 操作快递助手网页版 ERP (erp2.kuaidizs.cn)
///
/// 页面流程：
///   1. 首页 (index.html) → 点击「待发货订单」数字卡片 → 跳转订单列表
///   2. 订单列表 (#/trade/index) → 点击「查询」按钮 → 加载表格数据
///   3. 解析 DataGrid 行 → 提取订单字段（淘宝订单号、线下备注=采购单号、旗子等）
///
/// 定位器集中在 Selectors 静态类，页面改版时只需修改此处。
/// </summary>
public class KuaidiHelperRpa : RpaBase, IKuaidiHelperRpa
{
    #region 定位器（基于快递助手网页版 DOM 结构）

    /// <summary>
    /// 快递助手页面定位器集合
    ///
    /// 基于截图分析 (2026-07-03)：
    /// - 首页: https://erp2.kuaidizs.cn/index.html
    /// - 订单列表: https://erp2.kuaidizs.cn/index.html#/trade/index
    ///
    /// ⚠️ 如果页面改版，请更新以下选择器。
    /// 可用浏览器 F12 开发者工具验证元素。
    /// </summary>
    public static class Selectors
    {
        // ── 登录相关 ──
        /// <summary>登录用户名输入框（如需登录时使用）</summary>
        public const string LoginUser = "input[type='text'], input[name='username'], input[placeholder*='账号']";

        /// <summary>登录密码输入框</summary>
        public const string LoginPass = "input[type='password'], input[name='password'], input[placeholder*='密码']";

        /// <summary>登录按钮</summary>
        public const string LoginBtn = "button[type='submit'], .login-btn, [class*=login] button, input[value*='登录']";

        // ── 首页概览 ──
        /// <summary>首页 URL</summary>

        /// <summary>「待发货订单」卡片容器（包含标题和数字）</summary>
        /// <remarks>点击其中的数字即可跳转到订单列表页</remarks>
        public const string PendingShipCard = "//div[contains(.,'待发货订单')] | //*[@class][contains(.,'待发货')]";

        /// <summary>待发货订单卡片中的可点击数字（如 90）</summary>
        public const string PendingShipCount = $"{PendingShipCard}//a | {PendingShipCard}//*[text()[number()>0]] | //span[contains(@class,'num') and number(text())>0]";

        // ── 订单列表页 ──
        /// <summary>订单列表页 URL 特征（hash 路由）</summary>
        public const string OrderListUrlContains = "#/trade/index";

        /// <summary>查询按钮（基于实际DOM: button[type=submit].btn.btn-search）
        /// <remarks>快递助手订单页表单中的橙色"查询"提交按钮</remarks>
        public const string QueryButton =
            "//form//button[@type='submit'] | " +           // 策略1: 表单内 submit 按钮（最精确）
            "//button[contains(@class,'btn-search')]| " +   // 策略2: 按 class 匹配
            "//button[contains(@class,'btn-primary') and contains(.,'查询')] | " + // 策略3: primary 按钮+文本
            "//button[text()='查询']";                       // 策略4: 精确文本匹配

        // ── 数据表格（DIV-based 布局，非标准 table） ──
        /// <summary>
        /// 订单数据表格容器
        /// ⚠️ 快递助手使用 DIV 模拟表格布局，不是标准 table/tr/td 结构！
        /// 实际 DOM: 外层 div 包含多行 div，每行 div 内含多个子 div 作为列
        /// </summary>
        public const string OrderTable =
            "//div[contains(@class,'htbl__body')] | " +           // htbl body 容器（最可能）
            "//div[contains(@class,'table-body')] | " +           // table-body 容器
            "//div[contains(@class,'data-grid')] | " +             // data grid 容器
            "//div[contains(@class,'list-wrap')]";                 // list wrapper

        /// <summary>
        /// 表格中的所有数据行（DIV-based 行元素）
        /// 快递助手实际 DOM: 每行是一个 div，class 含 htbl__item/row/table-row 等
        /// 同时兼容标准 table 结构（保留原有逻辑）
        /// </summary>
        public const string OrderRows =
            // 策略1: htbl__body 下的子 div 行（基于截图分析的实际DOM）
            "//div[contains(@class,'htbl__body')]/div | " +
            "//div[contains(@class,'htbl__body')]//div[contains(@class,'item') or contains(@class,'row')] | " +
            // 策略2: table-body 下的直接子 div
            "//*[contains(@class,'table-body')]>div | " +
            // 策略3: 带 data-index/data-row 属性的 div
            "//div[@data-index or @data-row] | " +
            // 策略4: 兼容标准 table 结构（保留原有逻辑）
            "tbody tr, .el-table__row, tr[data-row-key], .ant-table-row";

        /// <summary>序号列单元格</summary>
        public const string ColIndex = "div:nth-child(1), td:first-child, td:nth-child(1)";

        /// <summary>昵称列（买家名称，可能含图标）</summary>
        public const string ColNickname = "div:nth-child(2), [class*=nickname], [class*=buyer], td:nth-child(2)";

        /// <summary>数量列</summary>
        public const string ColQuantity = "div:nth-child(3), [class*=quantity], [class*=num], td:nth-child(3)";

        /// <summary>收货地址列</summary>
        public const string ColAddress = "div:nth-child(4), [class*=address], td:nth-child(4)";

        /// <summary>订单标签列（唯品会/含到货通知等）</summary>
        public const string ColTags = "div:nth-child(5), [class*=tag], td:nth-child(5)";

        /// <summary>是否到货/单号列（绿色勾图标 = 已到货）</summary>
        public const string ColArrived = "div:nth-child(6), [class*=arrive], [class*=orderNo], td:nth-child(6)";

        /// <summary>订单备注列</summary>
        public const string ColOrderRemark = "div:nth-child(7), [class*=remark], td:nth-child(7)";

        /// <summary>留言备注列</summary>
        public const string ColMessageRemark = "div:nth-child(8), [class*=message], td:nth-child(8)";

        /// <summary>⭐ 线下备注列 = 拼多多采购单号（purchase_no）⭐</summary>
        public const string ColOfflineRemark = "div:nth-child(9), [class*=offline], [class*=line], td:nth-child(9)";

        /// <summary>产品内容列（含采购链接）</summary>
        public const string ColProductContent = "td:nth-child(10), [class*=product], [class*=goods]";

        /// <summary>订单来源列</summary>
        public const string ColSource = "td:nth-child(11), [class*=source]";

        /// <summary>操作列（更多/展开按钮）</summary>
        public const string ColAction = "td:last-child, [class*=action], [class*=operate]";

        // ── 分页 ──
        /// <summary>下一页按钮</summary>
        public const string NextPage = "//a[contains(.,'>') or contains(@class,'next')] | //button[contains(.,'下一页')] | //li[contains(@class,'next')]//a";

        /// <summary>当前页码显示（格式 "1 / 4"）</summary>
        public const string PageInfo = "//span[contains(text(),' / ')] | //li[contains(@class,'active') or contains(@class,'number')]/a";

        // ── 店铺切换 ──
        /// <summary>店铺切换下拉框（顶部导航或侧边栏）</summary>
        public const string StoreSwitch = "//select | //*[@class][contains(.,'店铺')]//select | [class*=store] select, [class*=shop] select";

        // ── 旗子操作（基于实际快递助手 DOM） ──
        /// <summary>
        /// 订单行中的旗子按钮（圆形彩色图标，在"留言备注"列）
        /// 实际DOM: 一个 span/i 元素，带有颜色背景色或特定class
        /// 灰旗=空心圆/灰色背景，绿旗=绿色实心圆，紫旗=紫色实心圆
        /// </summary>
        public const string FlagButtonInRow =
            "//tr[.//td[contains(.,'{ORDER_NO}')]]//span[contains(@class,'flag')] | " +
            "//tr[.//td[contains(.,'{ORDER_NO}')]]//i[contains(@class,'flag')] | " +
            "//tr[.//td[contains(.,'{ORDER_NO}')]]//*[contains(@class,'flag-icon') or contains(@class,'flag_btn') or contains(@class,'mark-icon')]";

        /// <summary>弹窗标题文本（用于确认弹窗已打开）</summary>
        public const string FlagDialogText = "批量修改备注";

        /// <summary>弹窗中的旗子颜色选择区域（包含多个圆形彩色图标）</summary>
        public const string FlagColorArea =
            "//div[contains(@class,'dialog') and contains(.,'批量修改备注')]//*[contains(@class,'flag')] | " +
            "//div[contains(.,'自动添加备注人')]//div[contains(@class,'color')] | " +
            "//*[contains(@class,'flag-color')]";

        /// <summary>弹窗中的绿色旗子选项</summary>
        public const string FlagGreenOption =
            "//div[contains(@class,'dialog') or contains(@class,'modal')]//*[contains(@style,'#00FF00') or contains(@style,'#00cc00') or contains(@style,'green') or contains(@style,'#4caf50') or contains(@class,'green')] | " +
            "//*[contains(@class,'color-item') and (contains(@class,'green') or contains(@data-color,'green'))]";

        /// <summary>弹窗中的"保存修改"按钮（橙色主按钮）</summary>
        public const string FlagSaveButton =
            "//button[contains(.,'保存修改')] | " +
            "//button[contains(@class,'btn-primary') and contains(.,'保存')] | " +
            "//*[contains(@class,'submit') and contains(.,'保存')]";

        /// <summary>弹窗关闭按钮（×）</summary>
        public const string FlagDialogClose =
            "//div[contains(@class,'dialog-close')] | " +
            "//div[contains(@class,'modal')]//*[contains(@class,'close')] | " +
            "//*[@class='el-dialog__close'] | //*[contains(@class,'close-btn')]";
    }

    #endregion

    /// <summary>WebDriver 是否已创建（用于替代基类 IsInitialized 的运行时判断）</summary>
    public bool DriverReady => _driver != null;

    /// <summary>
    /// 初始化 Selenium WebDriver（使用共享驱动）
    /// </summary>
    public override async Task InitAsync(RpaConfig config)
    {
        await base.InitAsync(config);  // 设置 Config, _wait
        IsInitialized = true;

        _logger.Information("[KuaidiHelper] ✅ WebDriver 初始化完成: Mode={Mode}, Timeout={Timeout}s",
            Config.BrowserMode, Config.TimeoutSeconds);
        _logger.Information("[KuaidiHelper] 📍 配置的快递助手网址: {Url}", Config.KuaidiHomeUrl);

        await Task.CompletedTask;
    }

    /// <summary>
    /// 确保已登录快递助手
    /// </summary>
    public override async Task EnsureLoginAsync()
    {
        if (!IsInitialized) throw new InvalidOperationException("RPA 未初始化");

        try
        {
            // 导航到首页
            _logger.Information("[KuaidiHelper] 🔗 正在导航到: {Url}", Config.KuaidiHomeUrl);
            NavigateToUrl(Config.KuaidiHomeUrl);

            // 立即检查当前 URL（可能在加载过程中）
            await Task.Delay(1000);
            _logger.Information("[KuaidiHelper] 📍 导航后当前 URL: {Url}, Title: {Title}",
                _driver.Url, _driver.Title);

            // 等待页面加载完成（使用 WebDriverWait 而不是固定延迟）
            _logger.Information("[KuaidiHelper] ⏳ 等待页面加载完成...");
            await WaitForPageReadyAsync();

            var currentUrl = _driver.Url;
            var pageTitle = _driver.Title;
            _logger.Information("[KuaidiHelper] ✅ 页面加载完成: URL={Url}, Title={Title}", currentUrl, pageTitle);

            // 判断是否已登录（首页能正常加载且不跳转到登录页）
            // 使用 try-catch 避免 IsElementPresentByXPath 抛出异常
            bool isLoggedIn = !currentUrl.Contains("login") && !currentUrl.Contains("Login");
            if (isLoggedIn)
            {
                // 再检查页面是否包含关键元素
                try
                {
                    isLoggedIn = IsElementPresentByXPath("//div[contains(.,'待发货订单')]") ||
                                 IsElementPresentByXPath("//div[contains(.,'订单概览')]") ||
                                 IsElementPresentByXPath("//*[contains(@class,'dashboard')]");
                    _logger.Information("[KuaidiHelper] 页面元素检查: isLoggedIn={IsLoggedIn}", isLoggedIn);
                }
                catch (Exception ex)
                {
                    // 如果检查元素失败，假设已登录（URL 不包含 login 就认为已登录）
                    _logger.Warning(ex, "[KuaidiHelper] 检查页面元素失败，但根据 URL 判断可能已登录");
                }
            }

            if (!isLoggedIn)
            {
                _logger.Warning("[KuaidiHelper] 检测到未登录状态，URL: {Url}", currentUrl);
                _logger.Warning("[KuaidiHelper] 请在弹出的浏览器中手动登录快递助手");
                _logger.Information("[KuaidiHelper] 等待用户完成登录...（最多等待120秒）");

                // 等待用户登录（轮询检查是否已登录）
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(2000);
                    try
                    {
                        currentUrl = _driver.Url;
                        bool loggedIn = !currentUrl.Contains("login") && !currentUrl.Contains("Login");

                        if (loggedIn)
                        {
                            // 再检查页面是否包含关键元素
                            try
                            {
                                loggedIn = IsElementPresentByXPath("//div[contains(.,'待发货订单')]") ||
                                           IsElementPresentByXPath("//div[contains(.,'订单概览')]");
                            }
                            catch
                            {
                                // 如果检查元素失败，假设已登录
                            }
                        }

                        if (loggedIn)
                        {
                            _logger.Information("[KuaidiHelper] 检测到登录成功，当前页: {Url}", currentUrl);
                            _logger.Information("[KuaidiHelper] 登录状态确认成功");
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "[KuaidiHelper] 检查登录状态时出错，继续等待...");
                    }
                }
                throw new TimeoutException("等待用户登录超时（120秒），请在浏览器中完成登录后重试");
            }

            _logger.Information("[KuaidiHelper] 登录状态确认成功");
        }
        catch (WebDriverTimeoutException)
        {
            _logger.Error("[KuaidiHelper] 页面加载超时");
            throw;
        }
    }

    /// <summary>
    /// 全量读取所有待发货订单（用于同步到本地 synced_orders 表）
    ///
    /// 操作流程：
    ///   1. 导航至首页
    ///   2. 点击「待发货订单」卡片数字 → 进入订单列表
    ///   3. 点击「查询」按钮 → 加载数据
    ///   4. 解析当前页表格行
    ///   5. 如有下一页则翻页继续采集
    /// </summary>
    public async Task<List<SyncedOrder>> GetAllOrdersAsync(int storeId, int maxCount = 200,
        Func<List<SyncedOrder>, Task<bool>>? onPageProcessed = null)
    {
        if (!IsInitialized) throw new InvalidOperationException("RPA 未初始化");

        var orders = new List<SyncedOrder>();
        var pageNum = 1;

        try
        {
            // Step 1: 导航到订单列表页
            await NavigateToOrderListPageAsync();

            while (orders.Count < maxCount)
            {
                // ═══ 只在第一页点击查询按钮（翻页后不要点查询，否则会重置回第1页！） ═══
                if (pageNum == 1)
                {
                    await ClickQueryButtonAsync();
                    await Task.Delay(1500);
                    await WaitForTableLoadAsync();
                    await Task.Delay(500);
                }

                // Step 2: 解析当前页数据
                var pageOrders = ParseCurrentPageOrders(storeId, maxCount - orders.Count);
                orders.AddRange(pageOrders);

                _logger.Information("[KuaidiHelper] 第 {Page} 页采集到 {Count} 条订单（累计 {Total}/{Max}）",
                    pageNum, pageOrders.Count, orders.Count, maxCount);

                // Step 3: 逐页处理回调（如改绿旗操作）
                if (onPageProcessed != null && pageOrders.Count > 0)
                {
                    var shouldContinue = await onPageProcessed(pageOrders);
                    if (!shouldContinue) break;
                }

                // Step 4: 检查是否有下一页
                if (pageOrders.Count == 0 || !await GoToNextPageAsync())
                    break;

                pageNum++;

                // 翻页后等待AJAX加载 + 数据渲染
                await Task.Delay(2000);
                await WaitForTableLoadAsync();
                await Task.Delay(500);
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[KuaidiHelper] GetAllOrders 失败于第 {Page} 页", pageNum);
            throw;
        }

        _logger.Information("[KuaidiHelper] 全量同步完成: 共 {Count} 条订单，共 {Pages} 页", orders.Count, pageNum);
        return orders;
    }

    /// <summary>
    /// 按旗子状态筛选订单（本地已存储的旗子状态）
    /// 注：快递助手本身没有"旗子"概念，旗子是我们系统自定义的状态标记。
    /// 此方法通过筛选条件获取对应状态的订单子集。
    /// </summary>
    public async Task<List<SyncedOrder>> GetOrdersByFlagAsync(string flag, int storeId, int maxCount = 100)
    {
        // 旗子状态映射到快递助手的筛选条件
        // white  → 无线下备注的订单
        // green  → 有线下备注但无物流轨迹
        // purple → 物流派送中
        // blue   → 已签收
        // red    → 异常（超时等）

        var allOrders = await GetAllOrdersAsync(storeId, maxCount);
        var filtered = FilterOrdersByFlag(allOrders, flag).Take(maxCount).ToList();

        _logger.Information("[KuaidiHelper] 按 {Flag} 旗子筛选出 {Count} 条", flag, filtered.Count);
        return filtered;
    }

    /// <summary>
    /// 修改订单旗子颜色（通过 RPA 在快递助手页面上执行操作）
    /// 工作流程：找到订单行 → 点击旗子图标 → 在弹出面板中选对应颜色
    /// </summary>
    /// <summary>
    /// 修改订单旗子颜色 — 基于快递助手真实 UI 操作流程
    /// 
    /// 实际操作流程（来自用户截图）：
    ///   1. 在订单列表找到目标行 → 点击该行的圆形旗子图标
    ///   2. 弹出「批量修改备注(行)」对话框
    ///   3. 在对话框中点击绿色圆形图标（旗子颜色选择区）
    ///   4. 点击「保存修改」（橙色按钮）→ 完成
    /// </summary>
    public async Task<bool> SetFlagAsync(string taobaoOrderNo, string targetFlag)
    {
        if (!IsInitialized) throw new InvalidOperationException("RPA 未初始化");

        var colorName = targetFlag switch
        {
            "green"  => "绿",
            "purple" => "紫",
            "blue"   => "蓝",
            "red"    => "红",
            _        => targetFlag
        };

        _logger.Information("[KuaidiHelper] 🚩 开始改旗: Order={Order}, Target={Color}旗", taobaoOrderNo, colorName);

        try
        {
            // ════════════════════════════════════════
            // Step 1: 确保在订单列表页
            // ════════════════════════════════════════
            await NavigateToOrderListPageAsync();
            await ClickQueryButtonAsync();

            // ════════════════════════════════════════
            // Step 2: 跨页查找目标订单行（订单可能在任意一页）
            // ════════════════════════════════════════
            IWebElement? orderRow = null;
            int searchPage = 1;
            int maxSearchPages = 10;

            while (searchPage <= maxSearchPages)
            {
                await WaitForTableLoadAsync();
                await Task.Delay(500);

                orderRow = await FindOrderRowAsync(taobaoOrderNo);
                if (orderRow != null) break;

                _logger.Information("[KuaidiHelper] 第 {Page} 页未找到订单，翻页继续搜索...", searchPage);
                if (!await GoToNextPageAsync())
                {
                    _logger.Information("[KuaidiHelper] 已到最后一页，停止搜索");
                    break;
                }
                searchPage++;
                await Task.Delay(3000); // 翻页后多等3秒确保事件绑定完成
            }

            if (orderRow == null)
            {
                _logger.Warning("[KuaidiHelper] ❌ 搜索了 {Pages} 页仍未找到订单: {Order}", searchPage, taobaoOrderNo);
                await TakeDiagnosticScreenshot("set_flag_row_not_found");
                return false;
            }

            // ════════════════════════════════════════
            // Step 3: 找旗子编辑按钮
            // ════════════════════════════════════════
            IWebElement? flagIcon = await FindFlagIconInRowAsync(orderRow, taobaoOrderNo);
            if (flagIcon == null)
            {
                _logger.Warning("[KuaidiHelper] ❌ 未找到旗子图标，订单: {Order}", taobaoOrderNo);
                await TakeDiagnosticScreenshot("set_flag_icon_not_found");
                return false;
            }

            // Step 4: 点击 → 弹窗 → 选色 → 保存（共用方法）
            return await ClickFlagAndSave(flagIcon, targetFlag, colorName, taobaoOrderNo);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[KuaidiHelper] 改旗异常: Order={Order}", taobaoOrderNo);
            await TakeDiagnosticScreenshot("set_flag_exception");
            return false;
        }
    }

    #region 改旗子辅助方法（基于快递助手真实 UI）

    /// <summary>在已加载数据的当前页面上直接改旗（不重新导航，不点查询按钮）</summary>
    public async Task<bool> SetFlagOnCurrentPage(string taobaoOrderNo, string targetFlag)
    {
        var colorName = targetFlag switch
        {
            "green"  => "绿",
            "purple" => "紫",
            "blue"   => "蓝",
            "red"    => "红",
            _        => targetFlag
        };

        try
        {
            // Step 1: 在当前页找订单行
            IWebElement? orderRow = await FindOrderRowAsync(taobaoOrderNo);
            if (orderRow == null)
            {
                _logger.Warning("[KuaidiHelper] 当前页未找到订单行: {Order}", taobaoOrderNo);
                return false;
            }

            // Step 2: 找旗子编辑按钮
            IWebElement? flagBtn = await FindFlagIconInRowAsync(orderRow, taobaoOrderNo);
            if (flagBtn == null) return false;

            // Step 3: 点击 → 弹窗 → 选色 → 保存
            return await ClickFlagAndSave(flagBtn, targetFlag, colorName, taobaoOrderNo);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[KuaidiHelper] 当前页改旗异常: {Order}", taobaoOrderNo);
            return false;
        }
    }

    /// <summary>点击旗子按钮 → 等弹窗 → 选颜色 → 保存（SetFlagAsync 和 SetFlagOnCurrentPage 共用）</summary>
    private async Task<bool> ClickFlagAndSave(IWebElement flagBtn, string targetFlag, string colorName, string orderNo)
    {
        var js = (IJavaScriptExecutor)_driver!;

        // 高亮
        js.ExecuteScript(@"arguments[0].style.outline = '3px solid red'; arguments[0].style.outlineOffset = '2px';", flagBtn);
        await Task.Delay(400);

        // 滚到中央并点击
        js.ExecuteScript("arguments[0].scrollIntoView({block:'center'});", flagBtn);
        await Task.Delay(300);
        await SimulateMouseClick(flagBtn, $"旗子图标({colorName}旗)");

        try { js.ExecuteScript("arguments[0].style.outline = '';", flagBtn); } catch { }

        // 等弹窗
        bool dialogAppeared = false;
        for (int i = 0; i < 15; i++)
        {
            await Task.Delay(1000);
            try
            {
                if (_driver!.PageSource.Contains("批量修改备注"))
                {
                    dialogAppeared = true;
                    _logger.Information("[KuaidiHelper] ✅ 弹窗已出现");
                    break;
                }
            }
            catch { }
        }

        if (!dialogAppeared)
        {
            _logger.Warning("[KuaidiHelper] ❌ 弹窗未出现");
            await TakeDiagnosticScreenshot("set_flag_no_dialog");
            return false;
        }

        await Task.Delay(500);

        // 选颜色
        _logger.Information("[KuaidiHelper] 正在选择{Color}色旗子...", colorName);
        if (!await SelectFlagColorInDialogAsync(targetFlag, colorName))
        {
            _logger.Warning("[KuaidiHelper] ❌ 选择{Color}色失败", colorName);
            try { CloseFlagDialogAsync().Wait(); } catch { }
            return false;
        }

        await Task.Delay(300);

        // 保存
        _logger.Information("[KuaidiHelper] 正在点击保存修改...");
        if (!await ClickSaveButtonAsync())
        {
            _logger.Warning("[KuaidiHelper] ❌ 点击保存修改失败");
            return false;
        }

        // 等弹窗关闭
        await Task.Delay(1500);
        for (int i = 0; i < 5; i++)
        {
            try
            {
                if (!_driver!.PageSource.Contains("批量修改备注")) break;
            }
            catch { }
            await Task.Delay(1000);
        }

        _logger.Information("[KuaidiHelper] ✅ 改旗成功! Order={Order}, Flag={Flag}旗", orderNo, colorName);
        return true;
    }

    /// <summary>在订单列表中查找包含目标订单号的行（支持 div-based 和 table-based 布局）</summary>
    private async Task<IWebElement?> FindOrderRowAsync(string orderNo)
    {
        _logger.Information("[KuaidiHelper] 查找订单行: {Order}", orderNo);

        // 精确查找：div[id="listItem{orderNo}"]
        try
        {
            var jsResult = (IWebElement?)((IJavaScriptExecutor)_driver).ExecuteScript(@"
                var orderId = arguments[0];

                // 精确 ID 匹配
                var row = document.getElementById('listItem' + orderId);
                if (row) return row;

                // 模糊匹配：id 包含订单号
                var rows = document.querySelectorAll('div[id^=""listItem""]');
                for (var i = 0; i < rows.length; i++) {
                    if (rows[i].id.indexOf(orderId) >= 0) return rows[i];
                }

                // 最后尝试：在所有 position-wrap 行中搜索包含订单号的文本
                for (var j = 0; j < rows.length; j++) {
                    var text = rows[j].innerText || '';
                    if (text.indexOf(orderId) >= 0) return rows[j];
                }

                return null;
            ", orderNo);

            if (jsResult != null)
            {
                _logger.Information("[KuaidiHelper] 找到订单行: Order={Order}, Id={Id}",
                    orderNo, jsResult.GetAttribute("id") ?? "(none)");
                return jsResult;
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[KuaidiHelper] JS查找订单行异常");
        }

        _logger.Warning("[KuaidiHelper] 未找到订单行: {Order}", orderNo);
        return null;
    }

    /// <summary>
    /// 在订单行中找到旗子圆形图标
    /// 快递助手实际DOM: 旗子在备注/留言列中，是小圆形彩色元素(12-20px)
    /// </summary>
        private async Task<IWebElement?> FindFlagIconInRowAsync(IWebElement row, string orderNo)
    {
        _logger.Information("[KuaidiHelper] 在行中搜索旗子编辑按钮(div.r-as-c.r-ml-10)...");

        // 精确查找：留言备注列中的 div.r-as-c.r-ml-10 是修改旗子的按钮
        try
        {
            var result = (IWebElement?)((IJavaScriptExecutor)_driver).ExecuteScript(@"
                var row = arguments[0];
                // 第一条 batch_tbtlt_message 中的 r-as-c r-ml-10 就是旗子编辑入口
                var flagBtn = row.querySelector('.batch_tbtlt_message div.r-as-c.r-ml-10');
                return flagBtn;
            ", row);

            if (result != null)
            {
                _logger.Information("[KuaidiHelper] 找到旗子编辑按钮: Tag={Tag}, Class={Class}",
                    result.TagName, result.GetAttribute("class") ?? "(none)");
                return result;
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[KuaidiHelper] JS查找旗子编辑按钮异常");
        }

        _logger.Warning("[KuaidiHelper] 未找到旗子编辑按钮，订单: {Order}", orderNo);
        return null;
    }

    /// <summary>在弹窗中选择目标颜色的旗子图标</summary>
    private async Task<bool> SelectFlagColorInDialogAsync(string targetFlag, string colorName)
    {
        _logger.Information("[KuaidiHelper] 正在选择 {Color} 色旗子...", colorName);

        // 基于真实DOM: .modify-memo-flag-item div + 末尾有"X旗"文字 + color:rgb()
        var clicked = (bool?)((IJavaScriptExecutor)_driver).ExecuteScript(@"
            var cname = arguments[1];  // ""绿"", ""紫"", ""蓝"", ""红""

            // Strategy 1: find .modify-memo-flag-item by text match (e.g. 绿旗)
            var items = document.querySelectorAll('.modify-memo-flag-item');
            for (var i = 0; i < items.length; i++) {
                var text = (items[i].innerText || '').trim();
                if (text.indexOf(cname) >= 0) {
                    items[i].click();
                    return true;
                }
            }

            // 策略2: 全局搜索含目标文字的 r-pointer div
            var allDivs = document.querySelectorAll('div.r-pointer, span.r-pointer, div[class*=flag]');
            for (var j = 0; j < allDivs.length; j++) {
                var t = (allDivs[j].innerText || '').trim();
                if (t.indexOf(cname + '旗') >= 0 || t === cname) {
                    allDivs[j].click();
                    return true;
                }
            }

            return false;
        ", targetFlag, colorName);

        if (clicked == true)
        {
            _logger.Information("[KuaidiHelper] ✅ 已选择 {Color} 色旗子", colorName);
            await Task.Delay(300);
            return true;
        }

        // 回退：尝试 XPath 选择器
        try
        {
            var selectors = Selectors.FlagGreenOption.Split('|').Select(s => s.Trim()).ToArray();
            foreach (var sel in selectors)
            {
                try
                {
                    var opt = _driver!.FindElement(By.XPath(sel));
                    if (opt != null && opt.Displayed)
                    {
                        await SimulateMouseClick(opt, $"{colorName}旗选项(XPath)");
                        return true;
                    }
                }
                catch { }
            }
        }
        catch { }

        _logger.Warning("[KuaidiHelper] ❌ 选择 {Color} 色失败", colorName);
        return false;
    }

    /// <summary>点击弹窗中的「保存修改」按钮</summary>
    private async Task<bool> ClickSaveButtonAsync()
    {
        // 策略1：通过文本内容查找「保存修改」按钮
        var saveBtn = (IWebElement?)((IJavaScriptExecutor)_driver).ExecuteScript(@"
            var btns = document.querySelectorAll('button, [type=submit], [role=button], a[class*=btn]');
            for (var i = 0; i < btns.length; i++) {
                var txt = (btns[i].innerText || '').trim();
                if (txt.indexOf('保存') >= 0 || txt.indexOf('提交') >= 0) {
                    // 优先匹配 保存修改 文本
                    if (txt.indexOf('保存修改') >= 0 || txt === '保存') {
                        return btns[i];
                    }
                }
            }
            return null;
        ");

        if (saveBtn != null)
        {
            _logger.Information("[KuaidiHelper] 找到保存按钮: Text='{Text}'", saveBtn.Text.Trim());
            
            // 高亮保存按钮
            var js = (IJavaScriptExecutor)_driver!;
            js.ExecuteScript(@"arguments[0].style.outline = '3px solid orange'; arguments[0].style.outlineOffset = '3px';", saveBtn);
            await Task.Delay(300);
            
            await SimulateMouseClick(saveBtn, "保存修改");
            
            try { js.ExecuteScript("arguments[0].style.outline = '';", saveBtn); } catch { }
            return true;
        }

        // 策略2：XPath 回退
        var selectors = Selectors.FlagSaveButton.Split('|').Select(s => s.Trim()).ToArray();
        foreach (var sel in selectors)
        {
            try
            {
                var btn = _driver!.FindElement(By.XPath(sel));
                if (btn != null && btn.Displayed)
                {
                    await SimulateMouseClick(btn, "保存修改(XPath)");
                    return true;
                }
            }
            catch { }
        }

        _logger.Warning("[KuaidiHelper] 未找到保存按钮！");
        return false;
    }

    /// <summary>关闭改旗弹窗（如果还开着的话）</summary>
    private async Task CloseFlagDialogAsync()
    {
        try
        {
            // 尝试点击关闭按钮（×）
            var closeSelectors = Selectors.FlagDialogClose.Split('|').Select(s => s.Trim()).ToArray();
            foreach (var sel in closeSelectors)
            {
                try
                {
                    var closeBtn = _driver!.FindElement(By.XPath(sel));
                    if (closeBtn != null && closeBtn.Displayed)
                    {
                        closeBtn.Click();
                        _logger.Debug("[KuaidiHelper] 已点击弹窗关闭按钮");
                        return;
                    }
                }
                catch { }
            }

            // 按 ESC 键关闭
            var actions = new OpenQA.Selenium.Interactions.Actions(_driver!);
            actions.SendKeys(Keys.Escape).Build().Perform();
            _logger.Debug("[KuaidiHelper] 已发送 ESC 关闭弹窗");
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[KuaidiHelper] 关闭弹窗失败（可忽略）");
        }
        await Task.CompletedTask;
    }

    #endregion

    /// <summary>
    /// 切换店铺（如多店铺场景需要切换账号或下拉选择）
    /// </summary>
    public async Task SwitchStoreAsync(string storeName)
    {
        if (!IsInitialized) throw new InvalidOperationException("RPA 未初始化");

        try
        {
            // 尝试找到店铺切换元素
            var storeElements = _driver!.FindElements(By.CssSelector(Selectors.StoreSwitch));

            if (storeElements.Any())
            {
                var select = storeElements.First();
                // 尝试 SelectElement 或点击方式
                try
                {
                    var selectElement = new SelectElement(select);
                    selectElement.SelectByText(storeName);
                }
                catch
                {
                    // 非 standard select，尝试点击
                    select.Click();
                    await Task.Delay(500);
                    var option = _driver.FindElement(By.XPath($"//option[contains(.,'{storeName}')]"));
                    option.Click();
                }

                _logger.Information("[KuaidiHelper] 已切换到店铺: {Store}", storeName);
                await Task.Delay(2000); // 等待切换生效
            }
            else
            {
                _logger.Warning("[KuaidiHelper] 未找到店铺切换元素，跳过切换");
            }
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "[KuaidiHelper] 切换店铺失败: {Store}", storeName);
        }
    }

    public override void Dispose()
    {
        // 不关闭共享驱动（由 RpaManager 管理）
        _logger.Information("[KuaidiHelper] 已释放（共享驱动保留）");
    }

    #region 私有方法：导航与交互

    /// <summary>导航至订单列表页（从首页点击「待发货订单」进入）</summary>
    private async Task NavigateToOrderListPageAsync()
    {
        // 先去首页
        _logger.Information("[KuaidiHelper] 正在导航到订单列表: {Url}", Config.KuaidiHomeUrl);
        NavigateToUrl(Config.KuaidiHomeUrl);
        await WaitForPageReadyAsync();

        // 检查是否已经在订单列表页
        if (_driver.Url.Contains(Selectors.OrderListUrlContains))
        {
            _logger.Debug("[KuaidiHelper] 已在订单列表页，无需跳转");
            return;
        }

        // 尝试多种策略找到「待发货订单」卡片并点击
        bool clicked = false;

        // 策略1: 直接 XPath 匹配文本
        foreach (var xpath in new[] {
            "//div[contains(.,'待发货订单')]//a",
            "//a[contains(.,'待发货订单')]",
            "//div[contains(.,'待发货')]//a[contains(.,'订单')]",
            "//div[contains(@class,'card') and contains(.,'待发货')]//a",
        })
        {
            try
            {
                var el = _wait?.Until(d => d.FindElement(By.XPath(xpath)));
                if (el != null && el.Displayed)
                {
                    await SimulateMouseClick(el!, "待发货订单卡片");
                    clicked = true;
                    break;
                }
            }
            catch { /* 尝试下一个选择器 */ }
        }

        // 策略2: 用 JS 找包含文字的可点击元素
        if (!clicked)
        {
            try
            {
                var jsExecutor = (IJavaScriptExecutor)_driver!;
                jsExecutor.ExecuteScript(@"
                    var cards = document.querySelectorAll('div, a, span');
                    for (var i = 0; i < cards.length; i++) {
                        if (cards[i].innerText.indexOf('待发货订单') >= 0) {
                            var links = cards[i].querySelectorAll('a, div[onclick], span[onclick]');
                            if (links.length > 0) { links[0].click(); return true; }
                            cards[i].click(); return true;
                        }
                    }
                    return false;
                ");
                clicked = true;
                await Task.Delay(1500);
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "[KuaidiHelper] JS 点击待发货订单卡片失败");
            }
        }

        // 策略3: 直接导航到订单列表 URL
        if (!clicked || !_driver.Url.Contains(Selectors.OrderListUrlContains))
        {
            _logger.Warning("[KuaidiHelper] 点击卡片未跳转，尝试直接访问订单列表页...");
            _driver.Navigate().GoToUrl(Config.KuaidiHomeUrl.Replace("index.html", "index.html#/trade/index"));
            // Note: 直接导航到订单列表（不走 NavigateToUrl 避免不必要的标签页切换）
            await Task.Delay(2000);
        }

        _logger.Information("[KuaidiHelper] 已导航至订单列表页: {Url}", _driver.Url);
    }

    /// <summary>点击查询按钮加载订单数据（使用模拟鼠标点击）</summary>
    private async Task ClickQueryButtonAsync()
    {
        _logger.Information("[KuaidiHelper] 正在查找并点击查询按钮...");

        // 先确认页面已加载完成
        await WaitForPageReadyAsync();
        await Task.Delay(1000); // 额外等待确保渲染完成

        IWebElement? btn = null;

        // ── 策略1: 使用基于实际DOM的精确选择器 ──
        var selectors = Selectors.QueryButton.Split('|').Select(s => s.Trim()).ToArray();
        for (int i = 0; i < selectors.Length; i++)
        {
            try
            {
                var selector = selectors[i];
                _logger.Debug("[KuaidiHelper] 尝试策略{Index}: {Selector}", i + 1, selector);

                btn = _wait?.Until(d =>
                {
                    try
                    {
                        var elements = d.FindElements(By.XPath(selector));
                        foreach (var el in elements)
                        {
                            if (el.Displayed && el.Enabled) return el;
                        }
                        return null;
                    }
                    catch (NoSuchElementException) { return null; }
                });

                if (btn != null)
                {
                    _logger.Information("[KuaidiHelper] ✅ 找到查询按钮（策略{Index}）: Tag={Tag}, Class={Class}, Text='{Text}'",
                        i + 1, btn.TagName, btn.GetAttribute("class"), btn.Text);
                    break;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "[KuaidiHelper] 策略{Index} 失败", i + 1);
            }
        }

        // ── 策略2: 通过 JS 直接在表单中查找 submit 按钮 ──
        if (btn == null)
        {
            try
            {
                var jsExecutor = (IJavaScriptExecutor)_driver!;
                var result = jsExecutor.ExecuteScript(@"
                    // 在所有表单中查找 submit 按钮
                    var forms = document.querySelectorAll('form');
                    for (var fi = 0; fi < forms.length; fi++) {
                        var btns = forms[fi].querySelectorAll('button[type=""submit""], input[type=""submit""]');
                        for (var bi = 0; bi < btns.length; bi++) {
                            if (btns[bi].offsetParent !== null) {  // 可见性检查
                                return {
                                    element: btns[bi],
                                    tag: btns[bi].tagName,
                                    cls: btns[bi].className,
                                    text: btns[bi].innerText || btns[bi].value
                                };
                            }
                        }
                    }
                    // 备选：任何可见的包含'查询'文本的 button
                    var allBtns = document.querySelectorAll('button');
                    for (var i = 0; i < allBtns.length; i++) {
                        var txt = (allBtns[i].innerText || '').trim();
                        if ((txt === '查询' || txt.indexOf('查询') >= 0) && allBtns[i].offsetParent !== null) {
                            return {
                                element: allBtns[i],
                                tag: allBtns[i].tagName,
                                cls: allBtns[i].className,
                                text: txt
                            };
                        }
                    }
                    return null;
                ");

                if (result != null)
                {
                    btn = ((Dictionary<string, object>)result)["element"] as IWebElement;
                    var info = (Dictionary<string, object>)result;
                    _logger.Information("[KuaidiHelper] ✅ 找到查询按钮（策略2: JS表单查找）: Tag={Tag}, Class={Class}, Text={Text}",
                        info["tag"], info["cls"], info["text"]);
                }
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "[KuaidiHelper] JS 表单查找失败");
            }
        }

        // ── 所有策略都失败了 ──
        if (btn == null)
        {
            _logger.Error("[KuaidiHelper] ❌ 未找到查询按钮！当前 URL: {Url}", _driver?.Url);

            // 输出页面上所有 button 元素帮助诊断
            try
            {
                var jsInfo = (string)((IJavaScriptExecutor)_driver!).ExecuteScript(@"
                    var btns = document.querySelectorAll('button, [type=""submit""]');
                    var info = 'Found ' + btns.length + ' buttons:';
                    for (var i = 0; i < btns.length; i++) {
                        info += '[' + i + '] tag=' + btns[i].tagName +
                               ' class=' + btns[i].className +
                               ' type=' + (btns[i].type || 'N/A') +
                               ' text=' + (btns[i].innerText || btns[i].value || '').trim() +
                               ' visible=' + (btns[i].offsetParent !== null) + '|';
                    }
                    return info;
                ");
                _logger.Error("[KuaidiHelper] Page buttons list: {Buttons}", jsInfo);
            }
            catch { }

            await TakeDiagnosticScreenshot("query_button_not_found");
            throw new NoSuchElementException("无法定位查询按钮 - 请查看上方日志中的按钮清单");
        }

        // 滚动到按钮可见区域
        var js = (IJavaScriptExecutor)_driver!;
        js.ExecuteScript("arguments[0].scrollIntoView({behavior: 'smooth', block: 'center'});", btn);
        await Task.Delay(500);

        // 用 JS 高亮按钮（方便用户看到正在点击哪个元素）
        js.ExecuteScript(@"arguments[0].style.outline = '3px solid red'; arguments[0].style.transition = 'outline 0.3s';", btn);
        await Task.Delay(300);

        // 模拟真实鼠标点击（使用 Actions 类）
        await SimulateMouseClick(btn, "查询按钮");

        // 移除高亮
        try { js.ExecuteScript("arguments[0].style.outline = '';", btn); } catch { }

        _logger.Information("[KuaidiHelper] ✅ 已成功点击查询按钮");

        // 等待数据加载（表格行出现或加载动画消失）
        await Task.Delay(Config.OperationDelaySec * 1000);
    }

    /// <summary>模拟真实鼠标移动和点击（防检测）</summary>
    private async Task SimulateMouseClick(IWebElement element, string elementName = "元素")
    {
        try
        {
            // 获取元素坐标
            var location = element.Location;
            var size = element.Size;
            int centerX = location.X + size.Width / 2;
            int centerY = location.Y + size.Height / 2;

            _logger.Debug("[KuaidiHelper] 模拟鼠标点击 {Name}: 位置=({X}, {Y})", elementName, centerX, centerY);

            // 使用 Selenium Actions 类模拟真实鼠标操作
            var actions = new OpenQA.Selenium.Interactions.Actions(_driver!);

            // 移动到元素中心（模拟人类鼠标轨迹：先随机偏移再修正）
            int offsetX = new Random().Next(-5, 6);  // 随机偏移 ±5 像素
            int offsetY = new Random().Next(-3, 4);  // 随机偏移 ±3 像素

            actions.MoveToElement(element, offsetX, offsetY)
                   .Pause(TimeSpan.FromMilliseconds(100 + new Random().Next(0, 200)))  // 随机停顿
                   .Click()
                   .Build()
                   .Perform();

            _logger.Information("[KuaidiHelper] 模拟鼠标点击完成: {Name}", elementName);
            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "[KuaidiHelper] Actions 点击失败，回退到普通 Click()");
            // 回退到普通点击
            await RetryAsync(async () =>
            {
                element.Click();
                await Task.CompletedTask;
            }, $"普通点击{elementName}");
        }
    }

    /// <summary>等待数据表格加载完成</summary>
    private async Task WaitForTableLoadAsync()
    {
        try
        {
            // 精确等待：div.position-wrap 出现（订单行容器）
            bool loaded = false;
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    var result = (bool?)((IJavaScriptExecutor)_driver).ExecuteScript(@"
                        var rows = document.querySelectorAll('div.position-wrap');
                        for (var i = 0; i < rows.length; i++) {
                            if (rows[i].offsetParent !== null) return true;
                        }
                        return false;
                    ");
                    if (result == true)
                    {
                        loaded = true;
                        _logger.Information("[KuaidiHelper] 表格数据已加载（第 {Iter} 次检测）", i + 1);
                        break;
                    }
                }
                catch { }
                await Task.Delay(600);
            }

            if (!loaded)
                _logger.Warning("[KuaidiHelper] 等待表格超时(12秒)，可能无数据或页面结构变化");
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[KuaidiHelper] WaitForTableLoad 异常");
        }
    }

    /// <summary>解析当前页面的表格行为 SyncedOrder 列表
    /// 精确选择器：div.position-wrap 为订单行容器（每页最多30条）</summary>
    private List<SyncedOrder> ParseCurrentPageOrders(int storeId, int remaining)
    {
        var orders = new List<SyncedOrder>();

        try
        {
            var jsResult = ((IJavaScriptExecutor)_driver!).ExecuteScript(@"
                var allOrders = [];

                var rows = document.querySelectorAll('div.position-wrap');

                for (var r = 0; r < rows.length; r++) {
                    var row = rows[r];
                    if (row.offsetParent === null) continue;

                    // 订单ID: 从 id 属性提取 listItem{ID} -> {ID}
                    var orderId = (row.id || '').replace(/^listItem/i, '');

                    var pkg = row.querySelector('.packageItem, .package-item');
                    if (!pkg) pkg = row;

                    function getCol(cls) {
                        var el = pkg.querySelector('.' + cls);
                        return el ? (el.innerText || '').trim() : '';
                    }

                    var msgCols = pkg.querySelectorAll('.batch_tbtlt_message');
                    var messageRemark = msgCols.length > 0 ? (msgCols[0].innerText || '').trim() : '';

                    // 精确提取线下备注：div[_nk=ouRr12k] span[_nk=ouRr8s]
                    var offlineRemark = '';
                    if (msgCols.length > 1) {
                        var remarkSpan = msgCols[1].querySelector('span[_nk=""ouRr8s""]');
                        offlineRemark = remarkSpan ? (remarkSpan.innerText || '').trim() : (msgCols[1].innerText || '').trim();
                    }

                    var flagColor = '';
                    if (msgCols.length > 0) {
                        var useEls = msgCols[0].querySelectorAll('use');
                        for (var u = 0; u < useEls.length; u++) {
                            var href = useEls[u].getAttribute('xlink:href') || useEls[u].getAttribute('href') || '';
                            if (href.indexOf('flag') >= 0) {
                                var parent = useEls[u].parentElement;
                                while (parent && parent.tagName !== 'SPAN') parent = parent.parentElement;
                                if (parent) {
                                    var style = parent.getAttribute('style') || '';
                                    var m = style.match(/color:\s*rgb\((\d+),\s*(\d+),\s*(\d+)\)/);
                                    if (m) flagColor = m[1] + ',' + m[2] + ',' + m[3];
                                }
                                break;
                            }
                        }
                    }

                    allOrders.push({
                        orderId: orderId,
                        index: getCol('batch_tbtlt_index'),
                        username: getCol('batch_tbtlt_username'),
                        quantity: getCol('batch_tbtlt_num'),
                        address: getCol('batch_tbtlt_address'),
                        serviceTag: getCol('batch_tbtlt_service_tag'),
                        express: getCol('batch_tbtlt_express'),
                        messageRemark: messageRemark,
                        offlineRemark: offlineRemark,
                        product: getCol('batch_tbtlt_product'),
                        tradeSource: getCol('batch_tbtlt_tradeId'),
                        flagColor: flagColor
                    });
                }

                return allOrders;
            ");

            _logger.Information("[KuaidiHelper] JS订单提取完成");

            if (jsResult is System.Collections.ObjectModel.ReadOnlyCollection<object> rawData && rawData.Count > 0)
            {
                _logger.Information("[KuaidiHelper] JS返回 {Count} 条订单（position-wrap精确匹配）", rawData.Count);

                var count = Math.Min(rawData.Count, remaining);
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var order = BuildSyncedOrderFromJsData(rawData[i], storeId, i);
                        if (order != null)
                        {
                            orders.Add(order);
                            _logger.Information("[KuaidiHelper] 第{Row}行: Order={Order}, PurchaseNo={Pno}, Flag={Flag}",
                                i + 1,
                                order.TaobaoOrderNo.Length > 16 ? order.TaobaoOrderNo.Substring(0, 16) + "..." : order.TaobaoOrderNo,
                                string.IsNullOrEmpty(order.PurchaseNo) ? "(none)" : (order.PurchaseNo.Length > 20 ? order.PurchaseNo.Substring(0, 20) + "..." : order.PurchaseNo),
                                order.Flag ?? "(null)");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Warning(ex, "[KuaidiHelper] 第 {Row} 行构建订单失败", i + 1);
                    }
                }

                _logger.Information("[KuaidiHelper] 本页解析完成: {Parsed}/{Total}", orders.Count, rawData.Count);
            }
            else
            {
                _logger.Warning("[KuaidiHelper] JS未返回订单数据! 类型={Type}",
                    jsResult?.GetType().Name ?? "null");
                TakeDiagnosticScreenshot("js_no_data");
                DumpDomStructureForDebug();
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "[KuaidiHelper] ParseCurrentPageOrders 异常");
            try { TakeDiagnosticScreenshot("parse_exception"); } catch { }
        }

        return orders;
    }

    /// <summary>Dump页面DOM结构到日志，辅助调试为什么找不到行</summary>
    private void DumpDomStructureForDebug()
    {
        try
        {
            var domInfo = (string?)((IJavaScriptExecutor)_driver!).ExecuteScript(@"
                var info = '=== DOM 结构诊断 ===' + '\n';
                
                // 1. 页面基本信息
                info += 'URL: ' + location.href + '\n';
                info += 'Title: ' + document.title + '\n';
                info += '总div数: ' + document.querySelectorAll('div').length + '\n';
                info += '总table数: ' + document.querySelectorAll('table').length + '\n';

                // 2. 找所有 class 含 table/list/grid/body/row/item 的元素
                var containers = document.querySelectorAll(
                    '[class*=table], [class*=list], [class*=grid], [class*=body], '
                    + '[class*=row], [class*=item], [class*=data], [class*=content]'
                );
                info += '\n=== 可能的数据容器 (' + containers.length + '个) ===' + '\n';
                for (var i = 0; i < Math.min(containers.length, 15); i++) {
                    var c = containers[i];
                    info += '#' + i + ': <' + c.tagName + '> ';
                    info += 'class=' + ((c.className||'').substring(0, 80)) + ' ';
                    info += 'children=' + c.children.length + ' ';
                    info += 'visible=' + (c.offsetParent !== null) + ' ';
                    info += 'textLen=' + (c.innerText||'').length + '\n';
                    
                    // 显示前3个子元素的tag+class
                    for (var j = 0; j < Math.min(c.children.length, 3); j++) {
                        var ch = c.children[j];
                        info += '  子' + j + ': <' + ch.tagName + '> class=' 
                              + ((ch.className||'').substring(0,60)) 
                              + ' text=' + ((ch.innerText||'').substring(0,40)) + '\n';
                    }
                }

                // 3. 暴力搜索：找所有可能像数据行的元素
                info += '\n=== 暴力搜索候选行 ===' + '\n';
                var allDivs = document.querySelectorAll('div');
                var rowCount = 0;
                for (var d = 0; d < allDivs.length; d++) {
                    var dv = allDivs[d];
                    if (dv.offsetParent === null) continue;
                    if (dv.children.length < 4) continue;
                    if ((dv.innerText||'').length < 15) continue;
                    if ((dv.innerText||'').length > 3000) continue; // 太大的跳过
                    
                    rowCount++;
                    if (rowCount <= 10) {
                        info += '行#' + rowCount + ': <' + dv.tagName + '> '
                            + 'class=' + ((dv.className||'').substring(0,70))
                            + ' children=' + dv.children.length
                            + ' textLen=' + (dv.innerText||'').length
                            + ' preview=' + ((dv.innerText||'').trim().substring(0,100)) + '\n';
                            
                        // 输出前几个子元素的文本
                        var kids = dv.children;
                        for (var k = 0; k < Math.min(kids.length, 6); k++) {
                            info += '  [' + k + ']=' + ((kids[k].innerText||'').trim().substring(0,30)) + ' | ';
                        }
                        info += '\n';
                    }
                }
                info += '\n总计找到: ' + rowCount + ' 个候选行\n';
                
                // 4. 找所有 tr 元素
                var trs = document.querySelectorAll('tr');
                info += '\n=== TR元素 (' + trs.length + '个) ===' + '\n';
                for (var t = 0; t < Math.min(trs.length, 5); t++) {
                    info += 'tr#' + t + ': visible=' + (trs[t].offsetParent !== null)
                        + ' children=' + trs[t].children.length
                        + ' text=' + ((trs[t].innerText||'').substring(0,60)) + '\n';
                }

                return info;
            ");
            
            if (!string.IsNullOrWhiteSpace(domInfo))
            {
                _logger.Warning("[KuaidiHelper] 📋 DOM结构诊断:\n{Dom}", domInfo);
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[KuaidiHelper] DOM dump 异常");
        }
    }

    /// <summary>将JS返回的单行数据构建为 SyncedOrder 对象</summary>
    private SyncedOrder? BuildSyncedOrderFromJsData(object rowData, int storeId, int rowIndex)
    {
        var dict = rowData as System.Collections.Generic.IDictionary<string, object>;
        if (dict == null) return null;

        string GetStr(string key)
        {
            if (!dict.ContainsKey(key)) return "";
            return dict[key]?.ToString()?.Trim() ?? "";
        }

        // 订单ID从 listItem{id} 提取
        var taobaoOrderNo = GetStr("orderId");
        if (string.IsNullOrWhiteSpace(taobaoOrderNo))
        {
            taobaoOrderNo = $"AUTO_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
        }

        // 线下备注 = 采购单号
        var offlineRemark = GetStr("offlineRemark");
        var purchaseNo = string.IsNullOrWhiteSpace(offlineRemark)
            ? null
            : offlineRemark.Replace("\r", "").Replace("\n", "").Trim();

        // 旗子颜色检测（从 JS 提取的 RGB 值映射）
        var flagColor = GetStr("flagColor");
        var flag = flagColor switch
        {
            "58,203,54" => "green",      // rgb(58, 203, 54)
            "186,47,255" => "purple",     // rgb(186, 47, 255)
            "64,169,255" => "blue",       // rgb(64, 169, 255)
            "255,77,79" => "red",         // rgb(255, 77, 79)
            _ => null                     // 无旗子或颜色未知
        };

        int.TryParse(GetStr("quantity"), out var qty);

        var address = GetStr("address");
        var product = GetStr("product");
        var username = GetStr("username");

        var buyerInfo = System.Text.Json.JsonSerializer.Serialize(new { address, username });
        var productInfo = System.Text.Json.JsonSerializer.Serialize(new
        {
            content = product,
            source = "kuaidi",
            qty = qty > 0 ? qty : 1
        });

        return new SyncedOrder
        {
            StoreId = storeId,
            TaobaoOrderNo = taobaoOrderNo,
            BuyerInfo = buyerInfo,
            ProductInfo = productInfo,
            Flag = flag,
            PurchaseNo = purchaseNo,
            LogisticsText = null,
            SyncedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            StoreName = $"store_{storeId}"
        };
    }

    /// <summary>解析单行表格为 SyncedOrder 对象</summary>
    private SyncedOrder? ParseSingleRow(IWebElement row, int storeId)
    {
        try
        {
            // 兼容两种表格结构：标准table(tr/td) 和 DIV模拟表格(div/div)
            var cells = row.FindElements(By.CssSelector("td, > div"));
            if (cells.Count < 4) return null; // 至少需要基本列数

            // 从各列提取文本内容
            string GetCellTextSafe(int index) => index < cells.Count ? cells[index].Text.Trim() : "";

            // 核心字段映射（基于截图中表格列顺序）
            var nickname = GetCellTextSafe(1);       // 昵称
            var quantityStr = GetCellTextSafe(2);     // 数量
            var address = GetCellTextSafe(3);         // 收货地址
            var tags = GetCellTextSafe(4);            // 订单标签
            var arrivedText = GetCellTextSafe(5);     // 是否到货/单号
            var orderRemark = GetCellTextSafe(6);     // 订单备注
            var messageRemark = GetCellTextSafe(7);   // 留言备注
            var offlineRemark = GetCellTextSafe(8);   // ★ 线下备注 = purchase_no ★
            var productContent = GetCellTextSafe(9);  // 产品内容（含采购链接）
            var source = GetCellTextSafe(10);         // 订单来源

            // 尝试从行的属性中提取淘宝订单号
            string taobaoOrderNo = "";
            try
            {
                taobaoOrderNo = row.GetAttribute("data-id")
                    ?? row.GetAttribute("data-order-no")
                    ?? row.GetAttribute("data-taobao-order")
                    ?? "";
            }
            catch { }

            // 如果没找到，用行内第一个链接或唯一标识
            if (string.IsNullOrEmpty(taobaoOrderNo))
            {
                try
                {
                    var link = row.FindElement(By.CssSelector("a"));
                    taobaoOrderNo = link.GetAttribute("href") ?? link.Text.Trim() ?? "";
                }
                catch { taobaoOrderNo = $"AUTO_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 8)}"; }
            }

            // 推断旗子状态
            var flag = InferFlagFromRow(arrivedText, offlineRemark, tags);

            // 清理线下备注中的空格和特殊字符
            var purchaseNo = string.IsNullOrWhiteSpace(offlineRemark)
                ? null
                : offlineRemark.Replace("\r", "").Replace("\n", "").Trim();

            // 构建买家信息 JSON
            var buyerInfo = System.Text.Json.JsonSerializer.Serialize(new
            {
                name = nickname,
                address = address
            });

            // 构建商品信息 JSON
            int.TryParse(quantityStr, out var qty);
            var productInfo = System.Text.Json.JsonSerializer.Serialize(new
            {
                content = productContent,
                source = source,
                tags = tags.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                qty = qty > 0 ? qty : 1
            });

            var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            return new SyncedOrder
            {
                StoreId = storeId,
                TaobaoOrderNo = taobaoOrderNo,
                BuyerInfo = buyerInfo,
                ProductInfo = productInfo,
                Flag = flag,
                PurchaseNo = purchaseNo,
                LogisticsText = arrivedText.Length > 0 ? $"【快递助手】{arrivedText}" : null,
                SyncedAt = now,
                StoreName = $"店铺_{storeId}"
            };
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "[KuaidiHelper] 单行解析异常");
            return null;
        }
    }

    /// <summary>根据行内容推断旗子状态</summary>
    private static string InferFlagFromRow(string arrivedText, string offlineRemark, string tags)
    {
        // 绿色勾图标 = 已到货 → green 或后续状态
        if (!string.IsNullOrWhiteSpace(arrivedText))
        {
            if (arrivedText.Contains("签收")) return "blue";
            if (arrivedText.Contains("派件") || arrivedText.Contains("配送")) return "purple";
            if (arrivedText.Contains("揽收")) return "green";
        }

        // ⚠️ 重要：不能根据"是否有线下订单号"推断旗子颜色
        // 因为网页上旗子的实际颜色需要实时读取（可能是灰旗/白旗/绿旗）
        // 这里只返回 null，让调用方知道"颜色未知，需要从网页重新读取"
        
        // 默认返回 null（颜色未知）— 调用方会将其视为"需要检查"的状态
        return null!;  // 返回 null 表示颜色未知
    }

    /// <summary>按旗子过滤订单（内存过滤）</summary>
    private static IEnumerable<SyncedOrder> FilterOrdersByFlag(List<SyncedOrder> orders, string flag)
    {
        return orders.Where(o => o.Flag == flag);
    }

    /// <summary>翻到下一页</summary>
    private async Task<bool> GoToNextPageAsync()
    {
        try
        {
            // 策略1: JS查找 ant-pagination-next 按钮（快递助手用Ant Design）
            var hasNext = (IWebElement?)((IJavaScriptExecutor)_driver!).ExecuteScript(@"
                var nextBtns = document.querySelectorAll(
                    'li.ant-pagination-next:not(.ant-pagination-disabled), ' +
                    'button.ant-pagination-item-link[title=""下一页""], ' +
                    'a[class*=next]:not([class*=disabled])'
                );
                for (var i = 0; i < nextBtns.length; i++) {
                    if (nextBtns[i].offsetParent !== null) return nextBtns[i];
                }
                return null;
            ");

            if (hasNext != null && hasNext.Displayed && hasNext.Enabled)
            {
                var js2 = (IJavaScriptExecutor)_driver!;
                js2.ExecuteScript("arguments[0].scrollIntoView(true);", hasNext);
                await Task.Delay(300);
                await RetryAsync(async () =>
                {
                    js2.ExecuteScript("arguments[0].click();", hasNext);
                    await Task.CompletedTask;
                }, "翻到下一页");
                await Task.Delay(2000); // 翻页等待2秒（AJAX加载）
                return true;
            }

            // 策略2: XPath 兜底
            var nextBtn = _driver!.FindElements(By.XPath(Selectors.NextPage)).FirstOrDefault();
            if (nextBtn != null && nextBtn.Displayed && nextBtn.Enabled)
            {
                var js3 = (IJavaScriptExecutor)_driver!;
                js3.ExecuteScript("arguments[0].scrollIntoView(true);", nextBtn);
                await Task.Delay(300);
                await RetryAsync(async () =>
                {
                    nextBtn!.Click();
                    await Task.CompletedTask;
                }, "翻到下一页(XPath)");
                await Task.Delay(2000);
                return true;
            }

            _logger.Information("[KuaidiHelper] 已是最后一页（未找到可用的下一页按钮）");
            return false;
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[KuaidiHelper] 无下一页或翻页失败");
            return false;
        }
    }

    /// <summary>等待页面基本就绪</summary>
    private async Task WaitForPageReadyAsync()
    {
        await Task.Delay(2000); // 基础等待
        try
        {
            _wait?.Until(d =>
            {
                var jsExec = (IJavaScriptExecutor)d;
                return jsExec.ExecuteScript("return document.readyState").ToString() == "complete";
            });
        }
        catch { /* 继续执行 */ }
    }

    /// <summary>保存诊断截图（用于调试元素定位问题）</summary>
    private async Task TakeDiagnosticScreenshot(string reason = "debug")
    {
        try
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var screenshotDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots");
            if (!Directory.Exists(screenshotDir))
                Directory.CreateDirectory(screenshotDir);

            var screenshotPath = Path.Combine(screenshotDir, $"kuaidi_{reason}_{timestamp}.png");

            // 使用 Screenshot 类获取截图
            var screenshot = (_driver as ITakesScreenshot)?.GetScreenshot();
            if (screenshot != null)
            {
                // 将截图保存为字节数组
                File.WriteAllBytes(screenshotPath, screenshot.AsByteArray);
                _logger.Information("[KuaidiHelper] 诊断截图已保存: {Path}", screenshotPath);
            }
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "[KuaidiHelper] 保存诊断截图失败");
        }
        await Task.CompletedTask;
    }

    /// <summary>检查元素是否存在</summary>
    private bool IsElementPresentByXPath(string xpath)
    {
        try
        {
            return _driver!.FindElements(By.XPath(xpath)).Count > 0;
        }
        catch { return false; }
    }

    #endregion
}
