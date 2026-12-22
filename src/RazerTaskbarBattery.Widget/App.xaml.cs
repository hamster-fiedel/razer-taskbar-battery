using System.Windows;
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
        var fileLog = new FileLog(OverlayManager.LogPath, settings.VerboseLog);
        LogSink log = fileLog.Write;
        log(LogLevel.Info, $"Widget starting (placement {settings.Placement}, poll {settings.PollIntervalSeconds} s).");

        DispatcherUnhandledException += (_, args) =>
        {
            log(LogLevel.Error, $"Unhandled UI exception: {args.Exception}");
            args.Handled = true;
        };

        var interval = TimeSpan.FromSeconds(Math.Max(2, settings.PollIntervalSeconds));
        var catalog = DeviceCatalog.Load(WidgetSettings.UserDevicesPath, msg => log(LogLevel.Warning, msg));
        _service = new BatteryPollingService(new PollingOptions
        {
            PollInterval = interval,
            Catalog = catalog,
            PreferredDevice = settings.Device,
        }, log);
        var viewModel = new WidgetViewModel(settings, interval);
        _overlays = new OverlayManager(settings, _service, catalog, viewModel, log);
        _service.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _overlays?.Dispose();
        _service?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
