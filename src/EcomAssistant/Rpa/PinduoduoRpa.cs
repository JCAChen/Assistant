using System.Threading;
using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;
using Serilog;

namespace EcomAssistant.Rpa;

/// <summary>
/// 拼多多买家版真实 Selenium RPA
///
/// 基于移动端网页版 (mobile.yangkeduo.com) 实现
///
/// 操作流程：
///   1. 打开 mobile.yangkeduo.com/orders.html
///   2. 搜索框输入采购单号 → 回车搜索
///   3. 在结果中找到目标订单卡片
///   4. 点击「查看物流」按钮
///   5. 解析物流轨迹文本区域
///   6. 返回完整物流信息字符串
/// </summary>
public class PinduoduoRpa : RpaBase, IPinduoduoRpa
{
    public string Platform => "pinduoduo";

    /// <summary>页面定位器</summary>
    public static class Selectors
    {
        // ========== 页面入口 ==========
        /// <summary>订单列表页 URL</summary>
        public const string OrdersUrl = "https://mobile.yangkeduo.com/orders.html";

        // ========== 搜索 ==========
        /// <summary>顶部搜索框</summary>
        public const string SearchInput = "input[placeholder*='搜索']";

        // ========== 订单卡片 ==========
        /// <summary>订单卡片容器</summary>
        public const string OrderCard = "//div[contains(@class,'order')] | //div[contains(@class,'react-item')]";
        /// <summary>订单中的商品标题（用于匹配采购单号/关键词）</summary>
        public const string ProductTitle = ".//div[contains(@class,'goods-name')]|.//*[contains(@class,'title')]";
        /// <summary>店铺名称</summary>
        public const string ShopName = ".//*[contains(@class,'store-name')]|.//*[contains(@class,'p-store-name')]";

        // ========== 物流操作 ==========
        /// <summary>查看物流按钮</summary>
        public const string ViewLogisticsBtn =
            "//*[text()='查看物流'] | //*[@class='logistics-info' or @data-testid='logistics-btn'] | //span[text()='查看物流']";
        /// <summary>物流详情弹窗/展开区域</summary>
        public const string LogisticsDetailPanel =
            "//*[contains(@class,'logistics-detail')] | //*[contains(@class,'trace-list')] | //div[contains(@class,'logistics-pop')]";
        /// <summary>物流轨迹文本（每一条）</summary>
        public const string LogisticsItem =
            ".//li[contains(@class,'trace')] | .//div[contains(@class,'logistics-row')]";
        /// <summary>物流摘要行（卡片上直接显示的那一行）</summary>
        public const string LogisticsSummary =
            "//*[contains(@class,'logistics-summary')] | //p[contains(@class,'delivery-text')]";

        // ========== Tab 切换 ==========
        /// <summary>待收货 Tab</summary>
        public const string TabPendingReceive = "//div[text()='待收货']|//span[text()='待收货']";
    }

    public new bool IsInitialized => _driver != null;

    public override async Task InitAsync(RpaConfig config)
    {
        await base.InitAsync(config);  // 设置 Config, 保留已注入的 _driver, 创建 _wait

        // 如果共享驱动已注入，使用移动端 User-Agent 覆盖
        if (_driver != null)
        {
            try
            {
                ((IJavaScriptExecutor)_driver).ExecuteScript(
                    "Object.defineProperty(navigator, 'userAgent', {get: function(){return 'Mozilla/5.0 (iPhone; CPU iPhone OS 16_0 like Mac OS X) AppleWebKit/605.1.15';}});");
            }
            catch { }
        }

        _logger.Information("[Pdd] WebDriver 初始化完成（共享驱动）: Mode={Mode}", config.BrowserMode);
        await Task.CompletedTask;
    }

    public override async Task EnsureLoginAsync()
    {
        if (!IsInitialized)
            throw new InvalidOperationException("请先调用 InitAsync");

        await RetryAsync(async () =>
        {
            _logger.Information("[Pdd] 正在新标签页中导航到: {Url}", Config.PddOrdersUrl);
            NavigateToUrl(Config.PddOrdersUrl);
            await SimulateDelay();
            _wait!.Until(d => ((IJavaScriptExecutor)d).ExecuteScript("return document.readyState").ToString() == "complete");

            _logger.Information("[Pdd] 页面加载完成: URL={CurrentUrl}, Title={Title}",
                _driver.Url, _driver.Title);

            // 检查是否需要登录：如果页面上有登录框/扫码提示，说明未登录
            var pageSource = _driver.PageSource.ToLower();
            bool needsLogin = pageSource.Contains("登录") || pageSource.Contains("login") ||
                              pageSource.Contains("扫码");

            _logger.Information("[Pdd] 登录检测结果: NeedsLogin={NeedsLogin}", needsLogin);

            if (needsLogin)
            {
                _logger.Warning("[Pdd] 检测到未登录状态，请在弹出的浏览器中手动登录拼多多");
                _logger.Information("[Pdd] 等待用户完成登录...（最多等待120秒）");

                // 等待用户登录（轮询检查是否跳转到订单页）
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(2000);
                    try
                    {
                        var currentUrl = _driver.Url;
                        if (currentUrl.Contains("orders") || currentUrl.Contains("order"))
                        {
                            _logger.Information("[Pdd] 检测到登录成功，当前页: {Url}", currentUrl);
                            return;
                        }
                    }
                    catch { }
                }
                throw new TimeoutException("等待用户登录超时（120秒），请在浏览器中完成登录后重试");
            }

            _logger.Information("[Pdd] 已处于登录状态");
        }, "确保登录");
    }

    /// <summary>
    /// 查询单个采购订单的物流轨迹（返回结构化结果含快递单号）
    ///
    /// 流程：打开新标签页 → 搜索采购单号 → 找到订单 → 点查看物流 → 关闭"不前往"弹窗 → 提取文本+单号
    /// </summary>
    public async Task<LogisticsResult> CheckLogisticsAsync(string purchaseNo)
    {
        if (!IsInitialized)
            throw new InvalidOperationException("RPA 未初始化");

        if (string.IsNullOrWhiteSpace(purchaseNo))
            return LogisticsResult.Failed("采购单号为空");

        _logger.Information("[Pdd] 开始查询物流: {PurchaseNo}", purchaseNo);

        return await RetryAsync(async () =>
        {
            // 1. 在新标签页中打开订单页
            NavigateToUrl(Config.PddOrdersUrl);
            await SimulateDelay();
            WaitForPageReady();

            // 2. 搜索框输入采购单号
            bool searched = false;
            try
            {
                var searchInput = _wait!.Until(d =>
                {
                    try { return d.FindElement(By.CssSelector(Selectors.SearchInput)); }
                    catch { return null; }
                });

                if (searchInput != null && searchInput.Displayed)
                {
                    searchInput.Clear();
                    searchInput.SendKeys(purchaseNo);
                    await Task.Delay(500);
                    searchInput.SendKeys(Keys.Return);
                    searched = true;
                    _logger.Information("[Pdd] 已在搜索框输入: {PurchaseNo}", purchaseNo);
                    await Task.Delay(2000);
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "[Pdd] 搜索框定位失败，将尝试遍历订单卡片");
            }

            // 3. 找订单 → 点"查看物流" → 关闭"不前往"弹窗 → 提取信息
            var (logisticsText, trackingNo) = await FindOrderAndExtractFullLogistics(purchaseNo, searched);

            if (string.IsNullOrEmpty(logisticsText))
            {
                _logger.Warning("[Pdd] 未查询到物流信息: {PurchaseNo}", purchaseNo);
                return LogisticsResult.Failed($"未找到采购单号 {purchaseNo} 的物流信息");
            }

            // 4. 判断是否已发货
            var firstLine = logisticsText.Split('\n')[0];
            bool isShipped = firstLine.Contains("已发货") || firstLine.Contains("运输中") ||
                             firstLine.Contains("派件") || firstLine.Contains("揽收") ||
                             firstLine.Contains("已揽收");

            _logger.Information("[Pdd] 物流查询成功: 单号={TrackingNo}, 状态={StatusPreview}",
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

    /// <summary>
    /// 在订单列表中找到目标订单并提取完整物流信息（包括快递单号）
    /// </summary>
    private async Task<(string text, string trackingNo)> FindOrderAndExtractFullLogistics(string purchaseNo, bool hasSearched)
    {
        // 策略 A：如果已经搜索过，尝试直接点第一个"查看物流"
        if (hasSearched)
        {
            var result = TryClickViewLogisticsFull();
            if (!string.IsNullOrEmpty(result.text))
                return result;
        }

        // 策略 B：遍历所有订单卡片
        var cards = _driver!.FindElements(By.XPath(Selectors.OrderCard));
        _logger.Information("[Pdd] 共找到 {Count} 个订单卡片", cards.Count);

        foreach (var card in cards)
        {
            try
            {
                var cardText = card.Text;
                if (cardText.Contains(purchaseNo) || cardText.Length > 10)
                {
                    _logger.Debug("[Pdd] 匹配到订单卡片，内容前50字: {Preview}",
                        cardText[..Math.Min(cardText.Length, 50)]);

                    var result = ExtractFullLogisticsFromCard(card);
                    if (!string.IsNullOrEmpty(result.text))
                        return result;
                }
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "[Pdd] 处理订单卡片时出错");
            }
        }

        // 策略 C：JS 兜底
        _logger.Debug("[Pdd] 尝试 JS 兜底方式获取物流信息");
        return TryClickViewLogisticsFull();
    }

    /// <summary>从单个订单卡片内提取完整物流信息（含快递单号）</summary>
    private (string text, string trackingNo) ExtractFullLogisticsFromCard(IWebElement card)
    {
        try
        {
            // 先看卡片上是否有直接的物流摘要
            try
            {
                var summaryEl = card.FindElement(By.XPath(".//*[contains(text(),'运输中') or contains(text(),'派件') or contains(text(),'签收') or contains(text(),'揽收')]"));
                if (summaryEl != null)
                {
                    var logisticsArea = card.FindElements(By.XPath(
                        ".//*[contains(@class,'logistics') or contains(@class,'delivery') or contains(@class,'trace')]"));
                    if (logisticsArea.Count > 0)
                    {
                        var text = string.Join("\n", logisticsArea.Select(e => e.Text.Trim()).Where(t => !string.IsNullOrEmpty(t)));
                        var tno = ExtractTrackingNo(text);
                        if (!string.IsNullOrEmpty(text)) return (text, tno);
                    }

                    var parent = summaryEl.FindElement(By.XPath(".."));
                    var parentText = parent?.Text?.Trim() ?? summaryEl.Text.Trim();
                    var parentTno = ExtractTrackingNo(parentText);
                    return (parentText, parentTno);
                }
            }
            catch { }

            // 点击"查看物流"按钮
            var viewBtns = card.FindElements(By.XPath(".//" + Selectors.ViewLogisticsBtn.TrimStart('/')));
            foreach (var btn in viewBtns)
            {
                try
                {
                    if (btn.Displayed)
                    {
                        ScrollToElement(btn);
                        btn.Click();
                        Thread.Sleep(1500);
                        return ExtractFullLogisticsFromPopup();
                    }
                }
                catch { }
            }

            return ("", "");
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[Pdd] 从卡片提取物流失败");
            return ("", "");
        }
    }

    /// <summary>点击页面上任意可见的「查看物流」按钮（完整版）</summary>
    private (string text, string trackingNo) TryClickViewLogisticsFull()
    {
        try
        {
            var buttons = _driver!.FindElements(By.XPath(Selectors.ViewLogisticsBtn));
            foreach (var btn in buttons)
            {
                if (btn.Displayed)
                {
                    _logger.Information("[Pdd] 找到「查看物流」按钮，点击...");
                    ScrollToElement(btn);
                    btn.Click();
                    Thread.Sleep(1500);
                    return ExtractFullLogisticsFromPopup();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[Pdd] 点击查看物流按钮失败");
        }
        return ("", "");
    }

    /// <summary>从物流详情弹窗中提取完整轨迹文本+快递单号，并关闭"不前往"弹窗</summary>
    private (string text, string trackingNo) ExtractFullLogisticsFromPopup()
    {
        var lines = new List<string>();
        string trackingNo = "";

        try
        {
            // 0. 先处理可能出现的"不前往"等弹窗
            DismissPopupIfPresent();

            // 1. 从物流详情面板提取文本
            var items = _driver!.FindElements(By.XPath(Selectors.LogisticsDetailPanel + "//li | " +
                Selectors.LogisticsDetailPanel + "//div[contains(@class,'item') or contains(@class,'row') or contains(@class,'line')]"));
            foreach (var item in items.Take(20))
            {
                var t = item.Text?.Trim();
                if (!string.IsNullOrEmpty(t) && t.Length > 3)
                    lines.Add(t);
            }

            // 2. 取面板整体文本
            if (lines.Count == 0)
            {
                var panel = _driver.FindElements(By.XPath(Selectors.LogisticsDetailPanel));
                if (panel.Count > 0)
                {
                    lines.Add(panel[0].Text.Trim());
                }
            }

            // 3. 正则兜底提取
            if (lines.Count == 0)
            {
                var allText = _driver.PageSource;
                var matches = System.Text.RegularExpressions.Regex.Matches(
                    allText, @"(?:运输中|派件|签收|揽收|到达|发出|派送|已发货|已签收|预计)[^\n<>]{5,80}");
                foreach (System.Text.RegularExpressions.Match m in matches.Take(5))
                {
                    lines.Add(m.Value.Trim());
                }
            }

            // 4. 提取快递单号
            var fullText = string.Join("\n", lines);
            trackingNo = ExtractTrackingNo(fullText);
        }
        catch (Exception ex)
        {
            _logger.Debug(ex, "[Pdd] 提取物流弹窗文本异常");
        }

        return (lines.Count > 0 ? string.Join("\n", lines) : "", trackingNo);
    }

    /// <summary>关闭"不前往"或其他干扰弹窗</summary>
    private void DismissPopupIfPresent()
    {
        try
        {
            // 常见的"不前往"、"暂不前往"、"取消"按钮
            var dismissSelectors = new[]
            {
                "//*[contains(text(),'不前往')]",
                "//*[contains(text(),'暂不')]",
                "//*[contains(text(),'取消')]",
                "//*[contains(@class,'dialog')]//*[contains(@class,'cancel')]",
                "//*[contains(@class,'popup')]//*[contains(@class,'close')]",
                "//*[contains(@class,'mask')]"
            };

            foreach (var sel in dismissSelectors)
            {
                try
                {
                    var el = _driver!.FindElement(By.XPath(sel));
                    if (el != null && el.Displayed)
                    {
                        el.Click();
                        _logger.Information("[Pdd] 已关闭弹窗: {Selector}", sel);
                        Thread.Sleep(500);
                        return;
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    /// <summary>从文本中提取快递单号</summary>
    private static string ExtractTrackingNo(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";

        // 策略1: 常见快递单号模式: 字母开头+10-20位数字/字母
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

    /// <summary>滚动元素到可视区</summary>
    private void ScrollToElement(IWebElement element)
    {
        ((IJavaScriptExecutor)_driver!).ExecuteScript(
            "arguments[0].scrollIntoView({behavior:'smooth',block:'center'});", element);
    }

    /// <summary>等待页面就绪</summary>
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
        _logger.Information("[Pdd] Selenium RPA 已释放（共享驱动保留）");
    }
}
