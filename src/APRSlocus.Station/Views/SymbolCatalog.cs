namespace APRSlocusStation.Views;

public sealed record SymbolOption(string Table, string Symbol, string Name, string Category)
{
    public string Key => $"{Table}{Symbol}";

    public string IconPath
    {
        get
        {
            var t = string.IsNullOrEmpty(Table) ? '/' : Table[0];
            var s = string.IsNullOrEmpty(Symbol) ? '>' : Symbol[0];
            return $"pack://siteoforigin:,,,/Assets/Web/syms/{((int)t):x2}{((int)s):x2}.png";
        }
    }

    public string Display => $"{Name}  {Table}{Symbol}";
}

public static class SymbolCatalog
{
    public static IReadOnlyList<SymbolOption> Common { get; } = new List<SymbolOption>
    {
        new("/", ">", "汽车", "移动"),
        new("/", "<", "摩托车", "移动"),
        new("/", "j", "吉普车", "移动"),
        new("/", "k", "卡车", "移动"),
        new("/", "x", "厢式车", "移动"),
        new("/", "a", "救护车", "移动"),
        new("/", "b", "巴士", "移动"),
        new("/", "f", "消防车", "移动"),
        new("/", "v", "警车", "移动"),
        new("/", "o", "直升机", "移动"),
        new("/", "^", "飞机", "移动"),
        new("/", "g", "帆船", "移动"),
        new("/", "c", "船", "移动"),
        new("/", "=", "轮船", "移动"),
        new("/", "u", "地铁", "移动"),
        new("/", "y", "天线", "移动"),

        new("/", "-", "固定台", "固定"),
        new("/", "[", "人员", "固定"),
        new("/", "n", "营地", "固定"),
        new("/", "h", "医院", "固定"),
        new("/", "r", "加油站", "固定"),
        new("/", "s", "学校", "固定"),
        new("/", "t", "树木", "固定"),
        new("/", "p", "停车场", "固定"),
        new("/", "T", "电话", "固定"),
        new("/", "I", "信息台", "固定"),

        new("/", "#", "数字中继", "基础设施"),
        new("/", "R", "中继台", "基础设施"),
        new("/", "&", "网关", "基础设施"),
        new("/", "N", "节点", "基础设施"),
        new("/", "S", "卫星", "基础设施"),

        new("/", "_", "气象站", "气象"),
        new("/", "W", "气象", "气象"),
        new("/", "U", "天气", "气象"),
        new("/", "!", "紧急", "其他"),
        new("/", "?", "未知", "其他"),
        new("/", "P", "停车", "其他"),
        new("/", "X", "设备", "其他"),
        new("/", "/", "标记", "其他"),
        new("/", "D", "D-Star", "其他"),
        new("/", "M", "麦克风", "其他"),
        new("/", "O", "操作员", "其他"),
        new("/", "Q", "QTH", "其他"),
        new("/", "Y", "中继", "其他"),
    };
}
