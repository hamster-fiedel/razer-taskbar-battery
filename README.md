# Razer Taskbar Battery

Shows the battery level of your wireless Razer mouse or keyboard directly on the Windows 11 taskbar.

![The widget at different battery levels, low, and charging](docs/screenshot.png)

> [!IMPORTANT]
> **This is an unofficial hobby project. I am not affiliated with Razer in any form**, and Razer has not endorsed or supported it.
> I just want to see the battery level of my mouse without opening another program.

It appears on the taskbar of every monitor, hides while a fullscreen app is running, and changes nothing on your device.

## Install

1. Download the ZIP from the [Releases page](https://github.com/hamster-fiedel/razer-taskbar-battery/releases) and extract it.
2. Open PowerShell in the extracted folder and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

The widget starts right away and with Windows from then on. No admin rights are needed.

To **update**, run the same command from the new version. To **uninstall**, run `Uninstall.ps1` the same way.

## Use

Connect your device by cable or 2.4 GHz receiver. The widget finds it by itself.

- **Hover** for details, such as the full name and the time of the last reading.
- **Left-click** to refresh now. It also refreshes every 10 seconds.
- **Right-click** for settings, log, device report and exit.

| You see | Meaning |
|---|---|
| Green battery with a bolt | Charging |
| Red battery | 15% or less |
| Dimmed, "no signal" | The device is asleep, off or out of range. You see the last reading. |
| Dimmed, "offline" | No supported device is connected |

## Supported devices

- **Tested:** Naga V3 Pro, Naga Pro
- **Should work, but untested:** 49 more mice and keyboards, including Basilisk, BlackWidow, Cobra, DeathAdder, DeathStalker, Mamba, Orochi and Viper models ([full list](https://github.com/hamster-fiedel/razer-taskbar-battery/blob/main/src/RazerTaskbarBattery.Core/devices.json))

**Is your device missing, not working, or working but listed as untested?** Please tell me:

1. Right-click the widget, choose **Report my device…** and follow the steps.
2. Click **Copy text** and paste it into a new [device report](https://github.com/hamster-fiedel/razer-taskbar-battery/issues/new?template=device-report.yml).

The report contains no user name or serial number.

## Settings

Right-click → **Open settings file**. Save the file, and the widget uses the new values after a few seconds.
If nothing changes, the file probably has a typing mistake: right-click → **Open log** shows where.

**What is shown**

| Setting | Default | What it does |
|---|---|---|
| `Device` | `""` | Only needed if you have several Razer devices: chooses which one is shown. Enter part of its name, e.g. `"Viper"` or `"BlackWidow"`. Empty = the first one that answers. |
| `Label` | `""` | The text below the battery, e.g. `"Mouse"`. Empty = short device name, such as `"Naga"`. |
| `ShowPercentage` | `true` | Shows the number inside the battery. `false` = battery only. |
| `LowBatteryPercent` | `15` | The battery turns red at this percentage. |

**Where it is shown**

| Setting | Default | What it does |
|---|---|---|
| `Placement` | `"LeftOfWidgets"` | Next to the weather button, or the tray icons if there is none. `"FarLeft"` = left edge of the taskbar. |
| `Gap` | `5` | Space between the widget and what is next to it. |
| `OffsetX` | `0` | Moves the widget to the right, or to the left with a negative number. |
| `ShowOnSecondaryTaskbars` | `true` | Shows it on every monitor. `false` = main monitor only. |
| `HideOverFullscreenApps` | `true` | Hides it during fullscreen games and videos. |

**Technical**

| Setting | Default | What it does |
|---|---|---|
| `PollIntervalSeconds` | `10` | Seconds between two readings. Less than 5 can cause problems. |
| `VerboseLog` | `false` | Writes more details to the log, for troubleshooting. |

## Limitations

- Only one device is shown at a time.
- Bluetooth and headsets are not supported.
- Windows has no official way to add something to the taskbar. An update could break the widget, and with many open apps their buttons can end up underneath it.
- When a tray icon appears, the widget moves left to make room. It moves back after 10 minutes, so that it doesn't jump all the time.
- I can only test on my own PC, so some setups are untested, such as monitors with different scaling or a PC without Razer Synapse.

## Contributing

Help is welcome, especially with new devices, and you don't need to be a programmer for that.
See [CONTRIBUTING.md](https://github.com/hamster-fiedel/razer-taskbar-battery/blob/main/CONTRIBUTING.md).

## License and credits

[GPL-2.0-or-later](LICENSE)

The device data comes from [**OpenRazer**](https://github.com/openrazer/openrazer), the open-source Razer driver for Linux.
Without its work, this app would only know my own mouse. OpenRazer is a separate project and is not involved in this one.

"Razer" and the product names are trademarks of their owners.
