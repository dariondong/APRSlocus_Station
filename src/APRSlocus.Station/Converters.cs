using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using APRSlocus.Core.Aprs;
using APRSlocus.Core.Messaging;
using APRSlocus.Core.Stations;
using APRSlocusStation.Localization;

namespace APRSlocusStation.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility.Visible;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not Visibility.Visible;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class InverseNullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class StatusToBrushConverter : IValueConverter
{
    public static readonly SolidColorBrush Online = new(Color.FromRgb(0x22, 0xC5, 0x5E));
    public static readonly SolidColorBrush Moving = new(Color.FromRgb(0xF5, 0x9E, 0x0B));
    public static readonly SolidColorBrush Stopped = new(Color.FromRgb(0x94, 0xA3, 0xB8));
    public static readonly SolidColorBrush Emergency = new(Color.FromRgb(0xEF, 0x44, 0x44));
    public static readonly SolidColorBrush Offline = new(Color.FromRgb(0x64, 0x74, 0x8B));

    static StatusToBrushConverter()
    {
        Online.Freeze(); Moving.Freeze(); Stopped.Freeze(); Emergency.Freeze(); Offline.Freeze();
    }

    private static bool IsLight
    {
        get
        {
            var brush = Application.Current?.TryFindResource("Bg") as SolidColorBrush;
            return brush is not null && brush.Color.R > 128;
        }
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var status = value switch
        {
            StationStatus s => s,
            Station st => st.EffectiveStatus,
            string s when Enum.TryParse<StationStatus>(s, true, out var parsed) => parsed,
            _ => StationStatus.Offline
        };
        if (IsLight)
        {
            return status switch
            {
                StationStatus.Online => new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)),
                StationStatus.Moving => new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)),
                StationStatus.Stopped => new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                StationStatus.Emergency => new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26)),
                _ => new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))
            };
        }
        return status switch
        {
            StationStatus.Online => Online,
            StationStatus.Moving => Moving,
            StationStatus.Stopped => Stopped,
            StationStatus.Emergency => Emergency,
            _ => Offline
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class StatusToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var status = value switch
        {
            StationStatus s => s,
            Station st => st.EffectiveStatus,
            _ => StationStatus.Offline
        };
        return Loc.T(status switch
        {
            StationStatus.Online => "在线",
            StationStatus.Moving => "移动",
            StationStatus.Stopped => "静止",
            StationStatus.Emergency => "紧急",
            _ => "离线"
        });
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SymbolToGlyphConverter : IValueConverter
{
    private static readonly Dictionary<string, string> Glyphs = new()
    {
        [">"] = "🚗", ["<"] = "🏍", ["j"] = "🚙", ["k"] = "🚚", ["x"] = "🚐",
        ["-"] = "🏠", ["_"] = "🌡", ["#"] = "📡", ["&"] = "🛰", ["R"] = "🔁",
        ["W"] = "🌦", ["w"] = "🌧", ["!"] = "⚠", ["/"] = "📍", ["="] = "🚢",
        ["^"] = "✈", ["a"] = "🚑", ["b"] = "🚌", ["c"] = "🚢", ["f"] = "🚒",
        ["g"] = "⛵", ["h"] = "🏥", ["i"] = "📻", ["n"] = "⛺", ["o"] = "🚁",
        ["p"] = "🅿", ["r"] = "⛽", ["s"] = "🚉", ["t"] = "🌲", ["u"] = "🚇",
        ["v"] = "🚓", ["y"] = "📶", ["["] = "👤", ["N"] = "💠", ["S"] = "🛰",
        ["T"] = "📞", ["U"] = "🌤", ["X"] = "🔧", ["Y"] = "📻", ["["] = "👤",
        ["\\"] = "📍"
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var key = value?.ToString() ?? "";
        return Glyphs.TryGetValue(key, out var glyph) ? glyph : "●";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class MessageForegroundConverter : IValueConverter
{
    private static readonly SolidColorBrush DarkMine = new(Color.FromRgb(0x09, 0x09, 0x0B));
    private static readonly SolidColorBrush DarkOther = new(Color.FromRgb(0xFA, 0xFA, 0xFA));
    private static readonly SolidColorBrush LightMine = new(Color.FromRgb(0xFA, 0xFA, 0xFA));
    private static readonly SolidColorBrush LightOther = new(Color.FromRgb(0x09, 0x09, 0x0B));

    static MessageForegroundConverter()
    {
        DarkMine.Freeze(); DarkOther.Freeze(); LightMine.Freeze(); LightOther.Freeze();
    }

    private static bool IsLight
    {
        get
        {
            var brush = Application.Current?.TryFindResource("Bg") as SolidColorBrush;
            return brush is not null && brush.Color.R > 128;
        }
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var light = IsLight;
        return value is true
            ? (light ? LightMine : DarkMine)
            : (light ? LightOther : DarkOther);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class MessageAlignmentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? HorizontalAlignment.Right : HorizontalAlignment.Left;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class MessageBackgroundConverter : IValueConverter
{
    private static readonly SolidColorBrush DarkMine = new(Color.FromRgb(0xFA, 0xFA, 0xFA));
    private static readonly SolidColorBrush DarkOther = new(Color.FromRgb(0x18, 0x18, 0x1B));
    private static readonly SolidColorBrush DarkSystem = new(Color.FromRgb(0x21, 0x21, 0x24));
    private static readonly SolidColorBrush LightMine = new(Color.FromRgb(0x09, 0x09, 0x0B));
    private static readonly SolidColorBrush LightOther = new(Color.FromRgb(0xF4, 0xF4, 0xF5));
    private static readonly SolidColorBrush LightSystem = new(Color.FromRgb(0xE4, 0xE4, 0xE7));

    static MessageBackgroundConverter()
    {
        DarkMine.Freeze(); DarkOther.Freeze(); DarkSystem.Freeze();
        LightMine.Freeze(); LightOther.Freeze(); LightSystem.Freeze();
    }

    private static bool IsLight
    {
        get
        {
            var brush = Application.Current?.TryFindResource("Bg") as SolidColorBrush;
            return brush is not null && brush.Color.R > 128;
        }
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var light = IsLight;
        if (value is ChatMessage m)
        {
            if (m.Direction == MessageDirection.System) return light ? LightSystem : DarkSystem;
            if (m.Direction == MessageDirection.Outgoing) return light ? LightMine : DarkMine;
        }
        return light ? LightOther : DarkOther;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class DeliveryToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not MessageDelivery d) return "";
        return d switch
        {
            MessageDelivery.Pending => "发送中…",
            MessageDelivery.Acked => "✓ 已送达",
            MessageDelivery.Failed => "! 未确认",
            MessageDelivery.Received => "已接收",
            MessageDelivery.Rejected => "✗ 被拒绝",
            _ => ""
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class DeliveryToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is MessageDelivery d
            ? d switch
            {
                MessageDelivery.Acked => new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E)),
                MessageDelivery.Failed => new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)),
                MessageDelivery.Rejected => new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)),
                _ => new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8))
            }
            : Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class UtcToLocalConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is DateTime dt)
            return dt.Kind == DateTimeKind.Utc ? dt.ToLocalTime() : dt;
        return value;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SecondsToAgeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not int seconds) return "";
        if (seconds < 60) return $"{seconds}s";
        if (seconds < 3600) return $"{seconds / 60}m";
        if (seconds < 86400) return $"{seconds / 3600}h";
        return $"{seconds / 86400}d";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class ZeroCountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var count = value switch
        {
            int i => i,
            System.Collections.ICollection c => c.Count,
            _ => 0
        };
        return count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var count = value switch
        {
            int i => i,
            string s => s.Length,
            System.Collections.ICollection c => c.Count,
            _ => 0
        };
        return count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class BoolToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var brush = Application.Current?.TryFindResource("Bg") as SolidColorBrush;
        var light = brush is not null && brush.Color.R > 128;
        if (value is true) return new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
        return new SolidColorBrush(light ? Color.FromRgb(0x94, 0xA3, 0xB8) : Color.FromRgb(0x64, 0x74, 0x8B));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
