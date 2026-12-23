using System.Windows;
using System.Windows.Threading;
using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Service;

namespace RazerTaskbarBattery.Widget;

/// <summary>
/// Taskbar widget host. The hardware work lives entirely in RazerTaskbarBattery.Service; this project
/// only renders <see cref="RazerTaskbarBattery.Core.Models.BatteryState"/> snapshots.
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private BatteryPollingService? _service;
    private OverlayManager? _overlays;
    private FileLog? _log;
    private WidgetSettings _settings = new();
    private DeviceCatalog? _catalog;
    private DispatcherTimer? _fileCheck;
    private readonly FileChange _settingsFile = new(WidgetSettings.FilePath);
    private readonly FileChange _devicesFile = new(WidgetSettings.UserDevicesPath);
    private bool _settingsChanged, _devicesChanged, _applying;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\RazerTaskbarBattery.Widget", out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }

        var bootLog = new FileLog(OverlayManager.LogPath, verbose: false);
        var settings = WidgetSettings.Load(msg => bootLog.Write(LogLevel.Warning, msg));
        _settings = settings;
        _log = bootLog;
        _log.Verbose = settings.VerboseLog;
        LogSink log = _log.Write;
        log(LogLevel.Info, $"Widget starting (placement {settings.Placement}, poll {settings.PollIntervalSeconds} s).");

        DispatcherUnhandledException += (_, args) =>
        {
            log(LogLevel.Error, $"Unhandled UI exception: {args.Exception}");
            args.Handled = true;
        };

        _catalog = LoadCatalog();
        _service = CreateService();
        var viewModel = new WidgetViewModel(settings, settings.PollInterval);
        _overlays = new OverlayManager(settings, _service, _catalog, viewModel, log);
        _service.Start();

        _fileCheck = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _fileCheck.Tick += async (_, _) => await ApplyChangedFilesAsync();
        _fileCheck.Start();
    }

    private DeviceCatalog LoadCatalog() =>
        DeviceCatalog.Load(WidgetSettings.UserDevicesPath, msg => _log!.Write(LogLevel.Warning, msg));

    private BatteryPollingService CreateService() => new(new PollingOptions
    {
        PollInterval = _settings.PollInterval,
        Catalog = _catalog,
        PreferredDevice = _settings.Device,
    }, _log!.Write);

    /// <summary>Applies a saved settings.json or devices.json without a restart.</summary>
    private async Task ApplyChangedFilesAsync()
    {
        _settingsChanged |= _settingsFile.Check();
        _devicesChanged |= _devicesFile.Check();
        if (_applying || !(_settingsChanged || _devicesChanged) || _overlays!.IsReportOpen) return;

        _applying = true;
        try
        {
            bool devicesChanged = _devicesChanged;
            var read = _settingsChanged ? WidgetSettings.TryRead(WidgetSettings.FilePath, msg => _log!.Write(LogLevel.Warning, msg)) : null;
            _settingsChanged = _devicesChanged = false;
            if (read is null && !devicesChanged) return;

            var old = _settings;
            _settings = read ?? old;
            _log!.Verbose = _settings.VerboseLog;

            // Only these need a new service. Otherwise keep it, and with it the last reading of a sleeping device.
            if (devicesChanged || _settings.Device != old.Device || _settings.PollInterval != old.PollInterval)
            {
                if (devicesChanged) _catalog = LoadCatalog();
                var oldService = _service!;
                _service = null;
                await oldService.DisposeAsync(); // first, so two services never use the device at once
                if (_overlays is null) return; // exited meanwhile
                _service = CreateService();
                _overlays.Apply(_settings, _service, _catalog!);
                _service.Start();
            }
            else
            {
                _overlays.Apply(_settings, _service!, _catalog!);
            }
            _log.Write(LogLevel.Info, "Changed settings applied.");
        }
        finally
        {
            _applying = false;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _fileCheck?.Stop();
        _overlays?.Dispose();
        _overlays = null;
        _service?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
