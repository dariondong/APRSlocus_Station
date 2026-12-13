using System.Windows;

namespace APRSlocusStation.Services;

/// <summary>在深色 / 白色主题之间切换。切换后由 App 重建主窗口。</summary>
public static class ThemeManager
{
    public static void Apply(string? theme)
    {
        var app = Application.Current;
        if (app is null) return;

        var file = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase)
            ? "Themes/Light.xaml"
            : "Themes/Dark.xaml";
        var dictionary = new ResourceDictionary
        {
            Source = new Uri(file, UriKind.Relative)
        };

        var merged = app.Resources.MergedDictionaries;
        for (var i = 0; i < merged.Count; i++)
        {
            var source = merged[i].Source?.OriginalString ?? "";
            if (source.Contains("Themes/", StringComparison.OrdinalIgnoreCase))
            {
                merged[i] = dictionary;
                return;
            }
        }
        merged.Insert(0, dictionary);
    }
}
