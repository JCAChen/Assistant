namespace EcomAssistant.Common;

public static class Constants
{
    public const string AppName = "电商助手";
    public const string Version = "1.0.0";

    public static class Status
    {
        public const int Pending = 0;
        public const int Listed = 1;
        public const int Delisted = 2;
        public const int Discarded = 3;
    }

    public static readonly Dictionary<int, string> StatusMap = new()
    {
        { Status.Pending, "待上架" },
        { Status.Listed, "已上架" },
        { Status.Delisted, "已下架" },
        { Status.Discarded, "废弃" }
    };

    public static readonly Dictionary<string, string> PlatformMap = new()
    {
        { "taobao", "淘宝" },
        { "tmall", "天猫" },
        { "1688", "1688" },
        { "pdd", "拼多多" },
        { "douyin", "抖音小店" }
    };

    public static class Flag
    {
        public const string White = "white";
        public const string Green = "green";
        public const string Purple = "purple";
        public const string Blue = "blue";
        public const string Red = "red";
    }

    public static readonly Dictionary<string, string> FlagMap = new()
    {
        { Flag.White, "待采购" },
        { Flag.Green, "已采购" },
        { Flag.Purple, "明日到货" },
        { Flag.Blue, "已发货" },
        { Flag.Red, "异常" }
    };
}
