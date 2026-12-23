using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RazerTaskbarBattery.Widget;

/// <summary>
/// Battery with an exact fill level and, optionally, the percentage inside. The small contact, or the
/// bolt while charging, is drawn just outside the right edge, so the battery itself stays centered.
/// The parent must leave <see cref="Overhang"/> free there.
/// </summary>
public sealed class BatteryIcon : FrameworkElement
{
    public const double BodyWidth = 32;
    public const double BodyHeight = 16;
    public const double Overhang = 8;

    private static readonly Geometry Bolt = CreateBolt();
    private static readonly Typeface NumberFont = new(
        new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    public static readonly DependencyProperty PercentProperty = Register<int?>(nameof(Percent), null);
    public static readonly DependencyProperty IsChargingProperty = Register(nameof(IsCharging), false);
    public static readonly DependencyProperty IsLowProperty = Register(nameof(IsLow), false);
    public static readonly DependencyProperty ShowNumberProperty = Register(nameof(ShowNumber), true);
    public static readonly DependencyProperty IsLightThemeProperty = Register(nameof(IsLightTheme), false);

    /// <summary>Null = not known yet. This is drawn as a dash, so that it can't be mistaken for 0%.</summary>
    public int? Percent { get => (int?)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public bool IsCharging { get => (bool)GetValue(IsChargingProperty); set => SetValue(IsChargingProperty, value); }
    public bool IsLow { get => (bool)GetValue(IsLowProperty); set => SetValue(IsLowProperty, value); }
    public bool ShowNumber { get => (bool)GetValue(ShowNumberProperty); set => SetValue(ShowNumberProperty, value); }
    public bool IsLightTheme { get => (bool)GetValue(IsLightThemeProperty); set => SetValue(IsLightThemeProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(BodyWidth, BodyHeight);

    protected override void OnRender(DrawingContext dc)
    {
        double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double Snap(double v) => Math.Round(v * scale) / scale;

        var normal = Solid(IsLightTheme ? 0xFF1A1A1A : 0xFFFFFFFF);
        var onFill = Solid(IsLightTheme ? 0xFFFFFFFF : 0xFF1A1A1A);
        var empty = Solid(IsLightTheme ? 0x40000000u : 0x50FFFFFF);
        var fill = IsCharging ? Solid(IsLightTheme ? 0xFF0F7B0F : 0xFF6CCB5F)
            : IsLow ? Solid(IsLightTheme ? 0xFFC42B1C : 0xFFFF99A4)
            : normal;

        double width = Snap(BodyWidth), height = Snap(BodyHeight);
        double level = Math.Clamp(Percent ?? 0, 0, 100) / 100.0;
        var filled = new Rect(0, 0, Snap(width * level), height);
        var rest = new Rect(filled.Width, 0, width - filled.Width, height);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), 5, 5));
        dc.DrawRectangle(empty, null, rest);
        dc.DrawRectangle(fill, null, filled);
        dc.Pop();

        if (IsCharging)
        {
            dc.PushTransform(new TranslateTransform(width + 1.5, (height - Bolt.Bounds.Height) / 2));
            dc.DrawGeometry(fill, null, Bolt);
            dc.Pop();
        }
        else
        {
            dc.DrawRoundedRectangle(level >= 1 ? fill : empty, null, new Rect(width + 1, (height - 5) / 2, 2, 5), 1, 1);
        }

        string? text = Percent is not int p ? "–" : ShowNumber ? p.ToString(CultureInfo.InvariantCulture) : null;
        if (text is null) return;

        // Drawn twice, so that each part of a digit contrasts with what is behind it.
        DrawNumber(filled, onFill);
        DrawNumber(rest, normal);

        void DrawNumber(Rect area, Brush brush)
        {
            if (area.Width <= 0) return;
            var number = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                NumberFont, 12, brush, null, TextOptions.GetTextFormattingMode(this), scale);
            dc.PushClip(new RectangleGeometry(area));
            dc.DrawText(number, new Point(Snap((width - number.Width) / 2), Snap((height - number.Height) / 2)));
            dc.Pop();
        }
    }

    private static DependencyProperty Register<T>(string name, T defaultValue) =>
        DependencyProperty.Register(name, typeof(T), typeof(BatteryIcon),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));

    private static SolidColorBrush Solid(uint argb)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        brush.Freeze();
        return brush;
    }

    private static Geometry CreateBolt()
    {
        var bolt = Geometry.Parse("M4,0 L0,6 L3,6 L2,10 L6,4 L3,4 Z");
        bolt.Freeze();
        return bolt;
    }
}
