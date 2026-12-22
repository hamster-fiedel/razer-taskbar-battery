using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RazerTaskbarBattery.Widget;

public enum WidgetPlacement
{
    /// <summary>Just left of the Windows Widgets (weather) button; left of the tray icons if Widgets is off.</summary>
    LeftOfWidgets,
    /// <summary>Far left edge of the taskbar (for centered taskbar icons).</summary>
    FarLeft,
}

/// <summary>Stored in %LOCALAPPDATA%\RazerTaskbarBattery\settings.json. Created with defaults on first run.</summary>
public sealed class WidgetSettings
{
    [JsonConverter(typeof(JsonStringEnumConverter<WidgetPlacement>))]
    public WidgetPlacement Placement { get; set; } = WidgetPlacement.LeftOfWidgets;

    /// <summary>Extra horizontal shift in DIPs (positive = right).</summary>
    public double OffsetX { get; set; }

    /// <summary>Gap between the widget and the button it sits next to, in DIPs.</summary>
    public double Gap { get; set; } = 4;

    /// <summary>Part of the model name, e.g. "Naga", if you have several devices. Empty = first one that answers.</summary>
    public string Device { get; set; } = "";

    /// <summary>Name shown on the taskbar. Empty = short model name.</summary>
    public string Label { get; set; } = "";

    public bool ShowOnSecondaryTaskbars { get; set; } = true;

    /// <summary>Default 10 s. 5 s was also verified to work; 2 s polling caused receiver timeouts.</summary>
    public int PollIntervalSeconds { get; set; } = 10;

    public int LowBatteryPercent { get; set; } = 15;

    public bool HideOverFullscreenApps { get; set; } = true;

    public bool VerboseLog { get; set; }

    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RazerTaskbarBattery");

    /// <summary>Optional: extra devices, same format as the built-in devices.json.</summary>
    public static string UserDevicesPath => Path.Combine(DataDirectory, "devices.json");

    public static string FilePath => Path.Combine(DataDirectory, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static WidgetSettings Load(Action<string> onError)
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new WidgetSettings();

            var defaults = new WidgetSettings();
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(defaults, JsonOptions));
            return defaults;
        }
        catch (Exception ex)
        {
            onError($"Could not read {FilePath}, using defaults: {ex.Message}");
            return new WidgetSettings();
        }
    }
}
