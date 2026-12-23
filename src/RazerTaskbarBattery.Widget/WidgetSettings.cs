using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    public double Gap { get; set; } = 5;

    /// <summary>Part of the model name, e.g. "Naga", if you have several devices. Empty = first one that answers.</summary>
    public string Device { get; set; } = "";

    /// <summary>Name shown on the taskbar. Empty = short model name.</summary>
    public string Label { get; set; } = "";

    /// <summary>Show the percentage inside the battery.</summary>
    public bool ShowPercentage { get; set; } = true;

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

    /// <summary>Never faster than every 2 s, and at least once per hour.</summary>
    [JsonIgnore]
    public TimeSpan PollInterval => TimeSpan.FromSeconds(Math.Clamp(PollIntervalSeconds, 2, 3600));

    /// <summary>Reads a changed file. Null if there is none or it has a mistake; the caller then keeps its settings.</summary>
    internal static WidgetSettings? TryRead(string path, Action<string> onError)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(path), JsonOptions)
                ?? throw new JsonException("The file is empty.");
        }
        catch (Exception ex)
        {
            onError($"Could not read {path}, keeping the current settings: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Adds settings that are new in this version to an existing file, so the user can see and change them.
    /// Existing values stay as they are. A file with comments is left alone, because they would be lost.
    /// </summary>
    internal static void AddMissing(string path, Action<string> onError)
    {
        try
        {
            JsonObject? file;
            try { file = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true }) as JsonObject; }
            catch (JsonException) { return; } // comments, or a mistake that is reported when the settings are read
            if (file is null) return;

            bool added = false;
            foreach (var (name, value) in JsonSerializer.SerializeToNode(new WidgetSettings(), JsonOptions)!.AsObject())
            {
                if (file.ContainsKey(name)) continue;
                file[name] = value?.DeepClone();
                added = true;
            }
            if (!added) return;

            // Write a complete file first, so a crash can't leave half a settings file behind.
            string temp = path + ".tmp";
            File.WriteAllText(temp, file.ToJsonString(new JsonSerializerOptions(JsonOptions) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            onError($"Could not add new settings to {path}: {ex.Message}");
        }
    }

    public static WidgetSettings Load(Action<string> onError)
    {
        try
        {
            if (File.Exists(FilePath))
            {
                AddMissing(FilePath, onError);
                return JsonSerializer.Deserialize<WidgetSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new WidgetSettings();
            }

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
