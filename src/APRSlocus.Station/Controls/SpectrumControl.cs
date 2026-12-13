using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace APRSlocusStation.Controls;

/// <summary>AFSK 频谱 + 瀑布图（DrawVisual + WriteableBitmap，低开销）。</summary>
public sealed class SpectrumControl : FrameworkElement
{
    private const int Bins = 512;
    private const int WaterfallRows = 150;
    private readonly float[] _spectrum = new float[Bins];
    private readonly int[] _pixels = new int[Bins * WaterfallRows];
    private WriteableBitmap? _waterfall;
    private double _level;
    private bool _isLight;

    public bool IsLight
    {
        get => _isLight;
        set { if (_isLight == value) return; _isLight = value; InvalidateVisual(); }
    }

    public SpectrumControl()
    {
        SnapsToDevicePixels = true;
        ClipToBounds = true;
        Loaded += (_, _) => EnsureBitmap();
        SizeChanged += (_, _) => EnsureBitmap();
    }

    public void Push(float[] spectrum, double level)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => Push(spectrum, level)));
            return;
        }
        _level = level;
        var n = Math.Min(Bins, spectrum.Length);
        Array.Clear(_spectrum);
        for (var i = 0; i < n; i++) _spectrum[i] = Math.Clamp(spectrum[i], 0f, 1f);

        EnsureBitmap();
        if (_waterfall is not null)
        {
            var stride = Bins;
            Array.Copy(_pixels, 0, _pixels, stride, stride * (WaterfallRows - 1));
            for (var x = 0; x < Bins; x++)
            {
                var v = _spectrum[x];
                _pixels[x] = ColorFor(v);
            }
            _waterfall.WritePixels(new Int32Rect(0, 0, Bins, WaterfallRows), _pixels, stride * 4, 0);
        }
        InvalidateVisual();
    }

    private void EnsureBitmap()
    {
        if (_waterfall is null && ActualWidth > 0)
        {
            _waterfall = new WriteableBitmap(Bins, WaterfallRows, 96, 96, PixelFormats.Bgra32, null);
        }
    }

    private int ColorFor(float v)
    {
        if (_isLight)
        {
            var c = (byte)Math.Clamp(250 - v * 210, 0, 255);
            return (255 << 24) | (c << 16) | (c << 8) | c;
        }
        // 0 → 深蓝，0.45 → 青，0.75 → 黄，1 → 白
        v = Math.Clamp(v, 0f, 1f);
        byte r, g, b;
        if (v < 0.45f)
        {
            var t = v / 0.45f;
            r = (byte)(8 + 20 * t);
            g = (byte)(16 + 150 * t);
            b = (byte)(32 + 190 * t);
        }
        else if (v < 0.75f)
        {
            var t = (v - 0.45f) / 0.30f;
            r = (byte)(28 + 220 * t);
            g = (byte)(166 + 60 * t);
            b = (byte)(222 - 170 * t);
        }
        else
        {
            var t = (v - 0.75f) / 0.25f;
            r = (byte)(248 + 7 * t);
            g = (byte)(226 + 29 * t);
            b = (byte)(52 + 203 * t);
        }
        return (255 << 24) | (r << 16) | (g << 8) | b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(new SolidColorBrush(_isLight ? Color.FromRgb(255, 255, 255) : Color.FromRgb(5, 5, 6)), null, new Rect(0, 0, w, h));

        var waterfallH = h * 0.58;
        var spectrumH = h - waterfallH - 22;
        var top = 6.0;

        // 网格
        var gridPen = new Pen(new SolidColorBrush(_isLight ? Color.FromRgb(228, 228, 231) : Color.FromArgb(50, 46, 69, 104)), 1);
        for (var i = 1; i < 8; i++)
        {
            var x = w * i / 8.0;
            dc.DrawLine(gridPen, new Point(x, top), new Point(x, top + spectrumH));
        }
        for (var i = 1; i < 4; i++)
        {
            var y = top + spectrumH * i / 4.0;
            dc.DrawLine(gridPen, new Point(0, y), new Point(w, y));
        }

        // 频谱曲线
        if (_spectrum.Length > 0)
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(0, top + spectrumH), true, true);
                for (var i = 0; i < Bins; i++)
                {
                    var x = w * i / (Bins - 1.0);
                    var y = top + spectrumH - _spectrum[i] * spectrumH;
                    g.LineTo(new Point(x, y), true, false);
                }
                g.LineTo(new Point(w, top + spectrumH), true, false);
            }
            geo.Freeze();
            var fill = _isLight
                ? new LinearGradientBrush(Color.FromArgb(40, 9, 9, 11), Color.FromArgb(4, 9, 9, 11), 90)
                : new LinearGradientBrush(Color.FromArgb(160, 34, 211, 238), Color.FromArgb(18, 34, 211, 238), 90);
            dc.DrawGeometry(fill, null, geo);

            var line = new StreamGeometry();
            using (var g = line.Open())
            {
                g.BeginFigure(new Point(0, top + spectrumH - _spectrum[0] * spectrumH), false, false);
                for (var i = 1; i < Bins; i++)
                {
                    var x = w * i / (Bins - 1.0);
                    var y = top + spectrumH - _spectrum[i] * spectrumH;
                    g.LineTo(new Point(x, y), true, false);
                }
            }
            line.Freeze();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(_isLight ? Color.FromRgb(9, 9, 11) : Color.FromRgb(34, 211, 238)), 1.2), line);
        }

        // 瀑布图
        if (_waterfall is not null)
        {
            dc.DrawImage(_waterfall, new Rect(0, top + spectrumH + 4, w, waterfallH - 4));
        }

        // 频率刻度（0–3300 Hz）
        var labelBrush = new SolidColorBrush(_isLight ? Color.FromRgb(82, 82, 91) : Color.FromRgb(95, 116, 147));
        var typeface = new Typeface("Cascadia Mono, Consolas");
        foreach (var hz in new[] { 300, 1200, 1700, 2200, 3000 })
        {
            var x = hz / 3300.0 * w;
            dc.DrawLine(new Pen(new SolidColorBrush(_isLight ? Color.FromArgb(80, 9, 9, 11) : Color.FromArgb(90, 95, 116, 147)), 1),
                new Point(x, top), new Point(x, top + spectrumH));
            var ft = new FormattedText($"{hz}", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, typeface, 9, labelBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(ft, new Point(Math.Min(w - 24, x + 2), top + spectrumH - 12));
        }

        // 频率说明
        var caption = new FormattedText("Bell 202 · mark 1200 / space 2200 Hz",
            System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei UI"), 9.5, labelBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(caption, new Point(6, 3));

        // 电平条
        var levelH = 4.0;
        dc.DrawRectangle(new SolidColorBrush(_isLight ? Color.FromRgb(228, 228, 231) : Color.FromRgb(22, 37, 61)), null,
            new Rect(0, h - levelH, w, levelH));
        var levelBrush = _level > 0.85
            ? new SolidColorBrush(Color.FromRgb(220, 38, 38))
            : new SolidColorBrush(_isLight ? Color.FromRgb(9, 9, 11) : Color.FromRgb(250, 250, 250));
        dc.DrawRectangle(levelBrush, null, new Rect(0, h - levelH, Math.Clamp(_level, 0, 1) * w, levelH));
    }
}
