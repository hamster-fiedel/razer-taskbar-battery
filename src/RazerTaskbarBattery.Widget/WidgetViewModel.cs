using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Media;
using RazerTaskbarBattery.Core.Models;

namespace RazerTaskbarBattery.Widget;

/// <summary>Turns a <see cref="BatteryState"/> into what the overlay shows. Shared by all overlay windows.</summary>
public sealed class WidgetViewModel(WidgetSettings settings, TimeSpan pollInterval) : INotifyPropertyChanged
{
    private int? _percent;
    private bool _isCharging;
    private bool _isLow;
    private string _detailText = "Razer";
    private string _toolTipText = "Razer Taskbar Battery: waiting for first reading…";
    private double _contentOpacity = 1.0;
    private Brush _foreground = Brushes.White;
    private Brush _hoverBackground = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    private bool _lightTheme;
    private BatteryState _last = BatteryState.Initial;

    /// <summary>Null until the first reading.</summary>
    public int? Percent { get => _percent; private set => Set(ref _percent, value); }
    public bool IsCharging { get => _isCharging; private set => Set(ref _isCharging, value); }
    public bool IsLow { get => _isLow; private set => Set(ref _isLow, value); }
    public bool ShowPercentage => settings.ShowPercentage;
    public bool LightTheme { get => _lightTheme; private set => Set(ref _lightTheme, value); }
    public string DetailText { get => _detailText; private set => Set(ref _detailText, value); }
    public string ToolTipText { get => _toolTipText; private set => Set(ref _toolTipText, value); }
    public double ContentOpacity { get => _contentOpacity; private set => Set(ref _contentOpacity, value); }
    public Brush Foreground { get => _foreground; private set => Set(ref _foreground, value); }
    public Brush HoverBackground { get => _hoverBackground; private set => Set(ref _hoverBackground, value); }

    public void Apply(WidgetSettings newSettings, TimeSpan newPollInterval)
    {
        settings = newSettings;
        pollInterval = newPollInterval;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowPercentage)));
        Update(_last, force: true);
    }

    public void SetTheme(bool lightTaskbar)
    {
        LightTheme = lightTaskbar;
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

        Percent = s.BatteryPercent;
        IsCharging = charging;
        IsLow = s.BatteryPercent <= settings.LowBatteryPercent && !charging;

        string label = !string.IsNullOrWhiteSpace(settings.Label) ? settings.Label.Trim() : s.Device?.Label ?? "Razer";
        // Kept short on purpose: the icon shows charging, and the tooltip has the connection and all details.
        DetailText = disconnected ? $"{label} · offline"
            : noSignal ? $"{label} · no signal"
            : label;

        ContentOpacity = disconnected || noSignal || s.BatteryPercent is null ? 0.55 : 1.0;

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
