using System.Threading;
using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;
using Serilog;

namespace EcomAssistant.Rpa;

/// <summary>
/// 淘宝买家版真实 Selenium RPA（采购物流查询）
///
/// 基于 PC 网页版 (buyertrade.taobao.com) 实现
///
/// 操作流程：
///   1. 打开 buyertrade.taobao.com/trade/itemlist/list_bought_items.htm
///   2. 在订单列表中搜索/匹配目标采购单号或商品信息
///   3. 点击「查看物流」链接
///   4. 解析物流详情面板中的轨迹文本
///   5. 返回完整物流信息字符串
/// </summary>
public class TaobaoRpa : RpaBase, ITaobaoRpa
{
    public string Platform => "taobao";

    /// <summary>页面定位器</summary>
    public static class Selectors
    {
        // ========== 页面入口 ==========
        /// <summary>已买到的宝贝 - 订单列表页 URL</summary>
        public const string OrdersUrl = "https://buyertrade.taobao.com/trade/itemlist/list_bought_items.htm";

        // ========== 订单搜索 ==========
        /// <summary>顶部搜索框（搜索订单）</summary>
        public const string SearchInput =
            "input#bought-search-input, input[name='searchInput'], input[placeholder*='搜索'], input[placeholder*='订单']";
        /// <summary>搜索按钮</summary>
        public const string SearchBtn =
            "#bought-search-btn, button[type='submit'], button:has-text('搜索')";

        // ========== 订单行 ==========
        /// <summary>每个订单的主容器</summary>
        public const string OrderItem = "//div[contains(@class,'order-item')] | //tr[contains(@class,'order')] | //div[contains(@id,'trade-no')]";
        /// <summary>订单号文本</summary>
        public const string OrderNoText = "//*[contains(text(),'订单号')] | //span[contains(@class,'order-num')]";
        /// <summary>店铺名称</summary>
        public const string ShopName = "//a[contains(@class,'shop-name')] | //span[contains(@class,'seller-nick')]";
        /// <summary>商品标题</summary>
        public const string ProductTitle = "//*[contains(@class,'item-title')] | //a[contains(@class,'item-detail')]";

        // ========== 物流操作 ==========
        /// <summary>查看物流链接/按钮</summary>
        public const string ViewLogisticsLink =
            "//*[text()='查看物流'] | //*[text()='物流详情'] | //a[contains(text(),'物流')]|//span[contains(@data-logistics,'true')]";
        /// <summary>物流详情弹窗/面板</summary>
        public const string LogisticsPanel =
            "//*[@id='J_LogisticsDetail'] | //*[contains(@class,'logistics-detail')] | //div[@class='logistics-info' or @class='logistics-popup'] | //div[contains(@id,'logistics')]";

        // ========== Tab 切换 ==========
        /// <summary>全部订单 tab</summary>
        public const string TabAllOrders = "//*[contains(text(),'全部订单') and not(contains(text(),'待'))]";

        // ========== 登录检测 ==========
        /// <summary>登录提示特征文字</summary>
        public const string LoginIndicator = "//div[contains(@class,'login')] | //iframe[contains(@src,'login')]";
    }

    public new bool IsInitialized => _driver != null;

    public override async Task InitAsync(RpaConfig config)
    {
        await base.InitAsync(config);  // 设置 Config, 保留已注入的 _driver, 创建 _wait

        _logger.Information("[Taobao] WebDriver 初始化完成（共享驱动）: Mode={Mode}", config.BrowserMode);
        await Task.CompletedTask;
    }

    public override async Task EnsureLoginAsync()
    {
        if (!IsInitialized)
            throw new InvalidOperationException("请先调用 InitAsync");

        await RetryAsync(async () =>
        {
            _logger.Information("[Taobao] 正在新标签页中导航到: {Url}", Config.TaobaoOrdersUrl);
            NavigateToUrl(Config.TaobaoOrdersUrl);
            await SimulateDelay();
            WaitForPageReady();

            _logger.Information("[Taobao] 页面加载完成: URL={CurrentUrl}, Title={Title}",
                _driver.Url, _driver.Title);

            var pageSource = _driver.PageSource.ToLower();
            bool needsLogin = pageSource.Contains("登录") ||
                              pageSource.Contains("login.taobao") ||
                              pageSource.Contains("扫码") ||
                              pageSource.Contains("密码登录");

            _logger.Information("[Taobao] 登录检测结果: NeedsLogin={NeedsLogin}", needsLogin);

            if (needsLogin)
            {
                _logger.Warning("[Taobao] 检测到未登录状态，请在弹出的浏览器中手动登录淘宝");
                _logger.Information("[Taobao] 等待用户完成登录...（最多等待120秒）");

                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(2000);
                    try
                    {
                        var currentUrl = _driver.Url;
                        if (currentUrl.Contains("itemlist") || currentUrl.Contains("bought"))
                        {
                            _logger.Information("[Taobao] 检测到登录成功，当前页: {Url}", currentUrl);
                            return;
                        }
                    }
                    catch { }
                }
                throw new TimeoutException("等待用户登录超时（120秒），请在浏览器中完成登录后重试");
            }

            _logger.Information("[Taobao] 已处于登录状态");
        }, "确保登录");
    }

    /// <summary>
    /// 查询单个采购订单的物流轨迹（返回结构化结果含快递单号）
    ///
    /// 流程：打开新标签页 → 搜索 → 找订单 → 点查看物流 → 提取文本+单号
    /// </summary>
    public async Task<LogisticsResult> CheckLogisticsAsync(string purchaseNo)
    {
        if (!IsInitialized)
            throw new InvalidOperationException("RPA 未初始化");

        if (string.IsNullOrWhiteSpace(purchaseNo))
            return LogisticsResult.Failed("采购单号为空");

        _logger.Information("[Taobao] 开始查询物流: {PurchaseNo}", purchaseNo);

        return await RetryAsync(async () =>
        {
            // 1. 在新标签页中打开订单页
            NavigateToUrl(Config.TaobaoOrdersUrl);
            await SimulateDelay();
            WaitForPageReady();

            // 2. 尝试使用搜索框搜索订单号
            bool searched = false;
            try
            {
                var searchEl = FindSearchInput();
                if (searchEl != null && searchEl.Displayed)
                {
                    searchEl.Clear();
                    searchEl.SendKeys(purchaseNo);
                    await Task.Delay(500);

                    try
                    {
                        var btn = _driver.FindElement(By.CssSelector("#bought-search-btn"));
                        if (btn?.Displayed == true) btn.Click();
                        else searchEl.SendKeys(Keys.Return);
                    }
                    catch { searchEl.SendKeys(Keys.Return); }

                    searched = true;
                    _logger.Information("[Taobao] 已在搜索框输入并搜索: {PurchaseNo}", purchaseNo);
                    await Task.Delay(2000);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "[Taobao] 搜索框操作失败，尝试遍历订单列表");
            }

            // 3. 在订单列表中查找目标并提取物流
            var (logisticsText, trackingNo) = await SearchOrderAndExtractFullLogistics(purchaseNo, searched);

            if (string.IsNullOrEmpty(logisticsText))
            {
                _logger.Warning("[Taobao] 未查询到物流信息: {PurchaseNo}", purchaseNo);
                return LogisticsResult.Failed($"未找到采购单号 {purchaseNo} 的物流信息");
            }

            // 4. 判断是否已发货
            var firstLine = logisticsText.Split('\n')[0];
            bool isShipped = firstLine.Contains("已发货") || firstLine.Contains("运输中") ||
                             firstLine.Contains("派件") || firstLine.Contains("揽收") ||
                             firstLine.Contains("已揽收");

            _logger.Information("[Taobao] 物流查询成功: 单号={TrackingNo}, 状态={Preview}",
                trackingNo, logisticsText[..Math.Min(logisticsText.Length, 50)]);

            return LogisticsResult.Ok(firstLine, logisticsText, trackingNo, isShipped);
        }, $"查询物流({purchaseNo})") ?? LogisticsResult.Failed($"查询失败: {purchaseNo}");
    }

    /// <summary>批量查询物流</summary>
    public async Task<Dictionary<string, LogisticsResult>> BatchCheckLogisticsAsync(List<string> purchaseNos)
    {
        var results = new Dictionary<string, LogisticsResult>();
        foreach (var no in purchaseNos)
        {
            results[no] = await CheckLogisticsAsync(no);
            await Task.Delay(Config.PddQueryDelaySec * 1000);
        }
        return results;
    }

    // ========== 内部方法 ==========

    private IWebElement? FindSearchInput()
    {
        foreach (var selector in Selectors.SearchInput.Split(','))
        {
            try
            {
                var el = _driver?.FindElement(By.CssSelector(selector.Trim()));
                if (el != null) return el;
            }
            catch { }
        }
        return null;
    }

    /// <summary>在订单列表中搜索并提取完整物流</summary>
    private async Task<(string text, string trackingNo)> SearchOrderAndExtractFullLogistics(string purchaseNo, bool hasSearched)
    {
        // 策略 A：如果已经搜索过，直接找结果中第一个订单的"查看物流"
        if (hasSearched)
        {
            var r = TryClickFirstViewLogisticsFull();
            if (!string.IsNullOrEmpty(r.text)) return r;
        }

        // 策略 B：遍历所有订单项
        var orders = _driver!.FindElements(By.XPath(Selectors.OrderItem));
        _logger.Debug("[Taobao] 共找到 {Count} 个订单项", orders.Count);

        foreach (var order in orders)
        {
            try
            {
                var text = order.Text;
                if (text.Contains(purchaseNo) || text.Contains("订单号"))
                {
                    _logger.Debug("[Taobao] 匹配订单项，预览: {Preview}",
                        text[..Math.Min(text.Length, 60)]);

                    var result = ExtractFullLogisticsFromOrder(order);
                    if (!string.IsNullOrEmpty(result.text)) return result;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "[Taobao] 处理订单项失败");
            }
        }

        // 策略 C：全页面 JS 兜底
        _logger.Debug("[Taobao] JS 兜底方式获取物流");
        return TryClickFirstViewLogisticsFull();
    }

    /// <summary>从单个订单元素提取完整物流</summary>
    private (string text, string trackingNo) ExtractFullLogisticsFromOrder(IWebElement order)
    {
        try
        {
            // 方式1：点击订单内的"查看物流"链接
            var links = order.FindElements(By.XPath(".//" +
                Selectors.ViewLogisticsLink.TrimStart('/')));

            foreach (var link in links)
            {
                try
                {
                    if (link.Displayed)
                    {
                        ScrollToElement(link);
                        link.Click();
                        Thread.Sleep(1500);
                        return ExtractFullLogisticsFromPanel();
                    }
                }
                catch { }
            }

            // 方式2：检查是否已有物流摘要文字
            var logisticsTexts = order.FindElements(By.XPath(
                ".//*[contains(text(),'运输中') or contains(text(),'派件') or contains(text(),'签收') " +
                "or contains(text(),'揽收') or contains(text(),'快递') or contains(text(),'预计')]"));
            if (logisticsTexts.Count > 0)
            {
                var parent = logisticsTexts[0].FindElement(By.XPath(".."));
                var t = parent.Text?.Trim() ?? "";
                var tno = ExtractTrackingNo(t);
                if (!string.IsNullOrEmpty(t) && t.Length > 5) return (t, tno);
            }

            return ("", "");
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[Taobao] 从订单提取物流失败");
            return ("", "");
        }
    }

    /// <summary>点击页面上第一个可用的"查看物流"（完整版）</summary>
    private (string text, string trackingNo) TryClickFirstViewLogisticsFull()
    {
        try
        {
            var links = _driver!.FindElements(By.XPath(Selectors.ViewLogisticsLink));
            foreach (var link in links)
            {
                if (link.Displayed)
                {
                    _logger.Information("[Taobao] 点击「查看物流」链接");
                    ScrollToElement(link);
                    link.Click();
                    Thread.Sleep(1500);
                    return ExtractFullLogisticsFromPanel();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[Taobao] 兜底点击查看物流失败");
        }
        return ("", "");
    }

    /// <summary>从物流详情面板提取轨迹文本+快递单号</summary>
    private (string text, string trackingNo) ExtractFullLogisticsFromPanel()
    {
        var lines = new List<string>();

        try
        {
            // 方式1：结构化物流面板
            var panelXpaths = Selectors.LogisticsPanel.Split('|');
            foreach (var xp in panelXpaths)
            {
                try
                {
                    var panels = _driver!.FindElements(By.XPath(xp.Trim()));
                    if (panels.Count > 0)
                    {
                        var panel = panels[0];
                        var rows = panel.FindElements(By.XPath(".//li | .//div[contains(@class,'row')] | .//div[contains(@class,'item')]"));
                        if (rows.Count > 0)
                            rows.Take(20).ToList().ForEach(r =>
                            {
                                var t = r.Text?.Trim();
                                if (!string.IsNullOrEmpty(t) && t.Length > 3) lines.Add(t);
                            });
                        else
                            lines.Add(panel.Text.Trim());

                        if (lines.Count > 0) break;
                    }
                }
                catch { }
            }

            // 方式2：正则从页面源码提取
            if (lines.Count == 0)
            {
                var src = _driver.PageSource;
                var matches = System.Text.RegularExpressions.Regex.Matches(src,
                    @"(?:运输|派件|签收|揽收|到达|发出|派送|已发货|已签收|预计|快递)[^\n<>]{4,80}");
                matches.Cast<System.Text.RegularExpressions.Match>().Take(5).ToList()
                    .ForEach(m => lines.Add(m.Value.Trim()));
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[Taobao] 提取物流面板文本异常");
        }

        var fullText = lines.Count > 0 ? string.Join("\n", lines) : "";
        var trackingNo = ExtractTrackingNo(fullText);
        return (fullText, trackingNo);
    }

    /// <summary>从文本中提取快递单号</summary>
    private static string ExtractTrackingNo(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        var patterns = new[]
        {
            @"(?:快递单号|运单号|物流单号|单号)[:：\s]*([A-Za-z0-9]{10,30})",
            @"(?:SF|YT|YD|ZTO|STO|YTO|DB|JD|EMS|HTKY|BEST)[0-9]{8,20}",
            @"[A-Z]{2}[0-9]{9,18}",
            @"[0-9]{12,20}"
        };

        foreach (var pattern in patterns)
        {
            var match = System.Text.RegularExpressions.Regex.Match(text, pattern);
            if (match.Success)
            {
                var no = match.Groups.Count > 1 ? match.Groups[1].Value : match.Value;
                return no.Trim();
            }
        }

        return "";
    }

    /// <summary>滚动到元素可视区</summary>
    private void ScrollToElement(IWebElement el)
    {
        ((IJavaScriptExecutor)_driver!).ExecuteScript(
            "arguments[0].scrollIntoView({behavior:'smooth',block:'center'});", el);
    }

    private void WaitForPageReady()
    {
        try
        {
            _wait?.Until(d =>
            {
                try { return ((string)((IJavaScriptExecutor)d).ExecuteScript("return document.readyState")) == "complete"; }
                catch { return false; }
            });
        }
        catch { /* 超时不阻塞 */ }
    }

    public override void Dispose()
    {
        // 不关闭共享驱动（由 RpaManager 管理）
        _driver = null;
        _logger.Information("[Taobao] Selenium RPA 已释放（共享驱动保留）");
    }
}
