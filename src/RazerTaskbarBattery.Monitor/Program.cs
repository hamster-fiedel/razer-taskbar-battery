using System.Globalization;
using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Hardware;
using RazerTaskbarBattery.Service;
using RazerTaskbarBattery.Service.Diagnostics;

// RazerTaskbarBattery.Monitor - diagnostic console for developers. Not part of the installed app.
//
//   RazerTaskbarBattery.Monitor               continuous monitoring, prints on visible changes
//   RazerTaskbarBattery.Monitor --once        one poll, print, exit (exit code 0 = battery read OK)
//   RazerTaskbarBattery.Monitor --list        list Razer HID collections; sends NO commands
//   RazerTaskbarBattery.Monitor --devices     print the device map
//   RazerTaskbarBattery.Monitor --probe PID  try to read the battery of an unlisted device
//   RazerTaskbarBattery.Monitor --device NAME only use the device whose name contains NAME
//   RazerTaskbarBattery.Monitor --all         print every poll, not only changes
//   RazerTaskbarBattery.Monitor --verbose     also print raw TX/RX packets
//   RazerTaskbarBattery.Monitor --interval N  poll interval in seconds (default 10)
//   RazerTaskbarBattery.Monitor --no-crc      do not reject responses with a bad CRC byte

var argSet = new HashSet<string>(args.Select(a => a.ToLowerInvariant()));
bool verbose = argSet.Contains("--verbose") || argSet.Contains("-v");
bool printAll = argSet.Contains("--all") || verbose;
bool validateCrc = !argSet.Contains("--no-crc");
int intervalSeconds = 10;
int idx = Array.FindIndex(args, a => a.Equals("--interval", StringComparison.OrdinalIgnoreCase));
if (idx >= 0 && idx + 1 < args.Length && int.TryParse(args[idx + 1], out var parsed) && parsed > 0)
    intervalSeconds = parsed;

if (argSet.Contains("--help") || argSet.Contains("-h") || argSet.Contains("/?"))
{
    Console.WriteLine("Usage: RazerTaskbarBattery.Monitor [--once | --list | --devices | --probe PID] [--device NAME] [--all] [--verbose] [--interval N] [--no-crc]");
    return 0;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
var consoleLock = new Lock();

void Log(LogLevel level, string message)
{
    if (level == LogLevel.Trace && !verbose) return;
    lock (consoleLock)
    {
        var color = Console.ForegroundColor;
        Console.ForegroundColor = level switch
        {
            LogLevel.Trace => ConsoleColor.DarkGray,
            LogLevel.Warning => ConsoleColor.Yellow,
            LogLevel.Error => ConsoleColor.Red,
            _ => ConsoleColor.Gray,
        };
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-7} {message}");
        Console.ForegroundColor = color;
    }
}

Console.WriteLine("Razer Taskbar Battery - hardware diagnostic (not the widget)");
Console.WriteLine();

string? ValueOf(string option)
{
    int i = Array.FindIndex(args, a => a.Equals(option, StringComparison.OrdinalIgnoreCase));
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

// Same optional user file as the widget uses.
var dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RazerTaskbarBattery");
var catalog = DeviceCatalog.Load(Path.Combine(dataDirectory, "devices.json"), m => Log(LogLevel.Warning, m));

if (argSet.Contains("--devices"))
{
    foreach (var m in catalog.Models.OrderBy(m => m.Name))
        Console.WriteLine($"{m.Name,-46} {m.Kind,-9} {(m.Verified ? "verified" : "unverified"),-11} {string.Join(", ", m.Products.Select(p => $"0x{p.ProductId:X4} {p.Connection}"))}");
    return 0;
}

if (argSet.Contains("--probe"))
{
    var text = ValueOf("--probe") ?? "";
    if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
    if (!ushort.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var pid))
    {
        Console.WriteLine("Usage: --probe 0x00AB   (find the PID with --list)");
        return 2;
    }
    var results = DeviceProbe.TestAll(HidDeviceEnumerator.EnumerateInterfaces(catalog, includeRejected: true).Where(i => i.ProductId == pid), Log);
    if (results.Count == 0) Console.WriteLine($"No command channel found for PID 0x{pid:X4}. Is the device connected?");
    foreach (var result in results) Console.WriteLine(DeviceReport.Describe(result));
    if (results.FirstOrDefault(r => r.Best is not null) is not { } working) return 1;
    Console.WriteLine(DeviceReport.MapEntry([(working, ConnectionType.Unknown)]));
    return 0;
}

if (argSet.Contains("--list"))
{
    var all = HidDeviceEnumerator.EnumerateInterfaces(catalog, includeRejected: true);
    if (all.Count == 0) Console.WriteLine("No Razer HID devices present.");
    foreach (var i in all) Console.WriteLine(i);
    return 0;
}

var options = new PollingOptions
{
    Catalog = catalog,
    PreferredDevice = ValueOf("--device"),
    PollInterval = TimeSpan.FromSeconds(intervalSeconds),
    Query = new QueryOptions { ValidateCrc = validateCrc },
    EnableDeviceNotifications = !argSet.Contains("--once"),
};

await using var service = new BatteryPollingService(options, Log);

void Print(BatteryState s)
{
    lock (consoleLock)
    {
        var color = Console.ForegroundColor;
        Console.ForegroundColor = s.Status switch
        {
            ConnectionStatus.Connected => ConsoleColor.Green,
            ConnectionStatus.Stale => ConsoleColor.Yellow,
            _ => ConsoleColor.Red,
        };
        string battery = s.BatteryPercent is int p ? $"{p,3}% (raw {s.RawBattery,3})" : "  --          ";
        Console.WriteLine(
            $"{DateTime.Now:HH:mm:ss.fff} STATE   {s.Status,-12} {s.Device?.Name ?? "-"}  {Describe(s.Connection),-10} battery {battery}  charging {s.Charging,-11}" +
            $"  batt@{Age(s.LastBatteryUpdate)} chg@{Age(s.LastChargingUpdate)}" +
            (s.LastError is null ? "" : $"\n                     last error: {s.LastError}"));
        Console.ForegroundColor = color;
    }
}

static string Describe(ConnectionType c) => c switch
{
    ConnectionType.Wired => "USB",
    ConnectionType.Wireless24GHz => "2.4 GHz",
    ConnectionType.Disconnected => "none",
    _ => "?",
};

static string Age(DateTimeOffset? t) => t is null ? "never" : $"{t.Value:HH:mm:ss}";

if (argSet.Contains("--once"))
{
    var state = await service.PollOnceAsync();
    Print(state);
    return state.Status == ConnectionStatus.Connected ? 0 : 1;
}

service.Publisher.StateChanged += (_, e) =>
{
    if (printAll || e.IsSignificant) Print(e.Current);
};

var exit = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; exit.TrySetResult(); };

Console.WriteLine($"Polling every {intervalSeconds} s. Prints on changes{(printAll ? " and every poll" : "")}. Press R to poll now, Ctrl+C to quit.");
Console.WriteLine();
service.Start();

_ = Task.Run(() =>
{
    while (!exit.Task.IsCompleted)
    {
        if (!Console.IsInputRedirected && Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.R)
        {
            Log(LogLevel.Info, "Manual refresh requested.");
            service.RequestRefresh();
        }
        Thread.Sleep(50);
    }
});

await exit.Task;
Console.WriteLine("Stopping...");
return 0;
