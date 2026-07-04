using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace EcomAssistant.Common;

public static class UrlHelper
{
    private static readonly Dictionary<string, Regex> PlatformPatterns = new()
    {
        ["taobao"] = new Regex(@"item\.taobao\.com.*[?&]id=(\d+)", RegexOptions.IgnoreCase),
        ["tmall"] = new Regex(@"detail\.tmall\.com.*[?&]id=(\d+)", RegexOptions.IgnoreCase),
        ["1688"] = new Regex(@"1688\.com/offer/(\d+)", RegexOptions.IgnoreCase),
        ["pdd"] = new Regex(@"goods_id=(\d+)", RegexOptions.IgnoreCase),
        ["douyin"] = new Regex(@"product/(\d+)", RegexOptions.IgnoreCase)
    };

    public static string Standardize(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return string.Empty;

        var url = rawUrl.Trim().ToLowerInvariant();

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var platform = DetectPlatform(url);
            if (!string.IsNullOrEmpty(platform) && PlatformPatterns.TryGetValue(platform, out var regex))
            {
                var match = regex.Match(url);
                if (match.Success)
                {
                    return platform switch
                    {
                        "taobao" => $"https://item.taobao.com/item.htm?id={match.Groups[1].Value}",
                        "tmall" => $"https://detail.tmall.com/item.htm?id={match.Groups[1].Value}",
                        "1688" => $"https://detail.1688.com/offer/{match.Groups[1].Value}.html",
                        _ => url
                    };
                }
            }

            var qs = System.Web.HttpUtility.ParseQueryString(uri.Query);
            var keep = new[] { "id", "goods_id" };
            var filtered = string.Join("&", qs.AllKeys
                .Where(k => k != null && keep.Any(x => x.Equals(k, StringComparison.OrdinalIgnoreCase)))
                .Select(k => $"{k}={qs[k]}"));

            return $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}{(string.IsNullOrEmpty(filtered) ? "" : "?" + filtered)}";
        }

        return url;
    }

    public static string ComputeMd5(string input)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string DetectPlatform(string url)
    {
        if (url.Contains("item.taobao.com"))
            return "taobao";
        if (url.Contains("detail.tmall.com"))
            return "tmall";
        if (url.Contains("1688.com"))
            return "1688";
        if (url.Contains("yangkeduo.com") || url.Contains("pinduoduo.com"))
            return "pdd";
        if (url.Contains("douyin.com"))
            return "douyin";
        return string.Empty;
    }

    public static string ExtractProductId(string url, string platform)
    {
        if (PlatformPatterns.TryGetValue(platform, out var regex))
        {
            var match = regex.Match(url.ToLowerInvariant());
            if (match.Success)
                return match.Groups[1].Value;
        }
        return string.Empty;
    }
}
