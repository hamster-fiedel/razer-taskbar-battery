using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Media;
using RazerTaskbarBattery.Core.Models;

namespace RazerTaskbarBattery.Widget;

/// <summary>Turns a <see cref="BatteryState"/> into what the overlay shows. Shared by all overlay windows.</summary>
public sealed class WidgetViewModel(WidgetSettings settings, TimeSpan pollInterval) : INotifyPropertyChanged
{
    // Segoe Fluent Icons / Segoe MDL2 Assets battery glyphs.
    // The code points are NOT contiguous: the "full" glyphs live elsewhere (checked by rendering the font).
    // Index = charge level 0..10.
    private static readonly int[] BatteryGlyphs =
        [0xE850, 0xE851, 0xE852, 0xE853, 0xE854, 0xE855, 0xE856, 0xE857, 0xE858, 0xE859, 0xE83F];
    private static readonly int[] ChargingGlyphs =
        [0xE85A, 0xE85B, 0xE85C, 0xE85D, 0xE85E, 0xE85F, 0xE860, 0xE861, 0xE862, 0xE83E, 0xEA93];
    private const string GlyphBatteryUnknown = "";

    private string _glyph = GlyphBatteryUnknown;
    private string _percentText = "—";
    private string _detailText = "Razer";
    private string _toolTipText = "Razer Taskbar Battery: waiting for first reading…";
    private double _contentOpacity = 1.0;
    private Brush _foreground = Brushes.White;
    private Brush _percentForeground = Brushes.White;
    private Brush _hoverBackground = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    private bool _lightTheme;
    private BatteryState _last = BatteryState.Initial;

    public string Glyph { get => _glyph; private set => Set(ref _glyph, value); }
    public string PercentText { get => _percentText; private set => Set(ref _percentText, value); }
    public string DetailText { get => _detailText; private set => Set(ref _detailText, value); }
    public string ToolTipText { get => _toolTipText; private set => Set(ref _toolTipText, value); }
    public double ContentOpacity { get => _contentOpacity; private set => Set(ref _contentOpacity, value); }
    public Brush Foreground { get => _foreground; private set => Set(ref _foreground, value); }
    public Brush PercentForeground { get => _percentForeground; private set => Set(ref _percentForeground, value); }
    public Brush HoverBackground { get => _hoverBackground; private set => Set(ref _hoverBackground, value); }

    public void SetTheme(bool lightTaskbar)
    {
        _lightTheme = lightTaskbar;
        Foreground = Freeze(new SolidColorBrush(lightTaskbar ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White));
        HoverBackground = Freeze(new SolidColorBrush(lightTaskbar ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)));
        Update(_last, force: true);
    }

    public void Update(BatteryState s, bool force = false)
    {
        if (!force && ReferenceEquals(s, _last)) { UpdateTimeDependent(s); return; }
        _last = s;
        UpdateTimeDependent(s);
    }

    private void UpdateTimeDependent(BatteryState s)
    {
        var now = DateTimeOffset.Now;
        var freshness = pollInterval * 3 + TimeSpan.FromSeconds(5);

        // One failed poll is normal radio noise; only show "no signal" after two in a row.
        bool noSignal = s.Status == ConnectionStatus.Stale && s.ConsecutiveFailedPolls >= 2;
        bool disconnected = s.Status == ConnectionStatus.Disconnected;

        // Show the charging bolt only for a recent, valid "charging" answer.
        bool charging = s.Charging == ChargingStatus.Charging && !disconnected
            && s.LastChargingUpdate is { } tc && now - tc <= freshness;

        if (s.BatteryPercent is int pct)
        {
            int level = Math.Clamp((int)Math.Round(pct / 10.0), 0, 10);
            Glyph = char.ConvertFromUtf32((charging ? ChargingGlyphs : BatteryGlyphs)[level]);
            PercentText = $"{pct}%";
        }
        else
        {
            Glyph = GlyphBatteryUnknown;
            PercentText = "—";
        }

        string label = !string.IsNullOrWhiteSpace(settings.Label) ? settings.Label.Trim() : s.Device?.Label ?? "Razer";
        // Kept short on purpose: the icon shows charging, and the tooltip has the connection and all details.
        DetailText = disconnected ? $"{label} · offline"
            : noSignal ? $"{label} · no signal"
            : label;

        ContentOpacity = disconnected || noSignal || s.BatteryPercent is null ? 0.55 : 1.0;

        bool low = s.BatteryPercent is int p && p <= settings.LowBatteryPercent && !charging;
        PercentForeground = low
            ? Freeze(new SolidColorBrush(_lightTheme ? Color.FromRgb(0xC4, 0x2B, 0x1C) : Color.FromRgb(0xFF, 0x99, 0xA4)))
            : Foreground;

        ToolTipText = BuildToolTip(s, now);
    }

    private static string BuildToolTip(BatteryState s, DateTimeOffset now)
    {
        var sb = new StringBuilder();
        sb.AppendLine(s.Device is null ? "Razer Taskbar Battery" : $"Razer {s.Device.Name}");
        sb.AppendLine(s.BatteryPercent is int p ? $"Battery: {p}%  (raw {s.RawBattery}/255)" : "Battery: no reading yet");
        sb.AppendLine($"Charging: {s.Charging switch
        {
            ChargingStatus.Charging => "yes",
            ChargingStatus.NotCharging => "no",
            ChargingStatus.FullyCharged => "fully charged",
            _ => s.Device?.ReportsCharging == false ? "not reported by this model" : "unknown",
        }}");
        sb.AppendLine($"Connection: {s.Connection switch
        {
            ConnectionType.Wired => $"USB cable (1532:{s.ProductId:X4})",
            ConnectionType.Wireless24GHz => $"2.4 GHz receiver (1532:{s.ProductId:X4})",
            ConnectionType.Disconnected => "none",
            _ => "unknown",
        }}");
        sb.AppendLine($"Status: {s.Status switch
        {
            ConnectionStatus.Connected => "connected",
            ConnectionStatus.Stale => "not responding (asleep or out of range?) - showing last values",
            _ => "disconnected - showing last values",
        }}");
        sb.AppendLine($"Battery read: {Ago(s.LastBatteryUpdate, now)}");
        sb.Append($"Charging read: {Ago(s.LastChargingUpdate, now)}");
        if (s.Status != ConnectionStatus.Connected && !string.IsNullOrEmpty(s.LastError))
            sb.Append($"\nLast error: {s.LastError}");
        sb.Append("\n\nClick: refresh now · Right-click: menu");
        return sb.ToString();
    }

    private static string Ago(DateTimeOffset? t, DateTimeOffset now)
    {
        if (t is null) return "never";
        var d = now - t.Value;
        string rel = d.TotalSeconds < 60 ? $"{(int)d.TotalSeconds} s ago"
            : d.TotalMinutes < 60 ? $"{(int)d.TotalMinutes} min ago"
            : $"{(int)d.TotalHours} h ago";
        return $"{t.Value:HH:mm:ss} ({rel})";
    }

    private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
