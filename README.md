# Razer Taskbar Battery

Shows the battery level of your wireless Razer mouse or keyboard directly on the Windows 11 taskbar.

![The widget on the taskbar](docs/screenshot.png)

> [!IMPORTANT]
> **This is an unofficial hobby project. I am not affiliated with Razer in any form**, and Razer has not endorsed or supported it.
> I just want to see the battery level of my mouse without opening another program.
> "Razer" and the product names are trademarks of their owners.

- Battery level and charging status at a glance; more details when you hover
- On the taskbar of every monitor, in light and dark mode
- Hides while a fullscreen app is running
- Asks the device itself and changes nothing on it

It builds on the work of [**OpenRazer**](https://github.com/openrazer/openrazer), the open-source Razer driver for Linux.
Without its documentation of the devices, this app would only know my own mouse.

## Install

1. Download the ZIP from the [Releases page](https://github.com/hamster-fiedel/razer-taskbar-battery/releases) and extract it.
2. Open PowerShell in the extracted folder and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

The widget appears on the taskbar and starts with Windows from then on. No admin rights are needed.

- **Update:** run the same command from the new version.
- **Uninstall:** run `Uninstall.ps1` the same way. `-KeepSettings` keeps settings and log.
- **Options:** `-NoAutoStart`, `-NoShortcut`, `-NoLaunch`
- **From the source code:** run the same command in the repository folder. This needs the .NET 11 SDK.

## Use

Connect your mouse or keyboard by cable or 2.4 GHz receiver. The widget finds it by itself.

- **Hover** to see charging status, connection and the time of the last reading.
- **Left-click** to refresh now. It also refreshes every 10 seconds.
- **Right-click** for settings, log, device report and exit.

| You see | Meaning |
|---|---|
| Bolt in the battery | The device is charging |
| Dimmed, "no signal" | The device is asleep, off or out of range. The percentage is the last reading. |
| Dimmed, "offline" | No supported device is connected |
| Red percentage | 15% or less and not charging |

## Supported devices

| Status | Devices |
|---|---|
| **Tested** | Naga V3 Pro, Naga Pro |
| **Should work, untested** | 49 more mice and keyboards, including Basilisk, Cobra, DeathAdder, Lancehead, Mamba, Naga, Orochi, Viper, BlackWidow and DeathStalker models |

The full list is in [devices.json](src/RazerTaskbarBattery.Core/devices.json). The values for the untested devices come from OpenRazer.

## Report a device

Your device is missing, doesn't work, or works although it is listed as untested? Please tell me:

1. Right-click the widget and choose **Report my device…**. This also works while it says "offline".
2. Follow the two steps: first test with the receiver, then with the cable.
   If it says that another program is using the device, close Razer Synapse for the test.
3. Click **Copy text** and paste it into a new
   [device report](https://github.com/hamster-fiedel/razer-taskbar-battery/issues/new?template=device-report.yml).

The test only asks for battery level and charging status. The report contains the Windows version, USB IDs and the answers,
but no user name, device paths or serial numbers.

## Limitations

- **Only one device is shown at a time.** If you have a Razer mouse and a Razer keyboard, the first one that answers is shown.
  To choose, set `Device` in the settings, for example to `"Viper"`.
- Bluetooth connections and headsets are not supported. Devices behind a Razer dock are untested.
- Windows 11 has no official way to put something on the taskbar, so a Windows update could break the widget.
- The taskbar does not reserve space for it. With many open apps, their buttons can end up underneath.

## Settings

Right-click → *Open settings file*. Restart the widget after a change.

| Key | Default | Meaning |
|---|---|---|
| `Device` | empty | Part of the model name, e.g. `"Viper"`, if you have several devices. Empty = the first one that answers. If it goes silent, another device of the same kind may be shown. |
| `Label` | empty | Name shown on the taskbar. Empty = short model name. |
| `Placement` | `LeftOfWidgets` | Left of the weather button, or of the tray icons if there is none. `FarLeft` = left edge, for centered taskbar icons. |
| `OffsetX`, `Gap` | `0`, `4` | Fine-tune the position |
| `ShowOnSecondaryTaskbars` | `true` | |
| `PollIntervalSeconds` | `10` | On the Naga V3 Pro, polling every 2 s was followed by receiver timeouts; 5 s was fine. |
| `LowBatteryPercent` | `15` | |
| `HideOverFullscreenApps` | `true` | |
| `VerboseLog` | `false` | Logs every packet |

## Add a device yourself

### On your own PC

If an unlisted device answers, the report ends with a map entry. Fill in the name and save it as
`%LOCALAPPDATA%\RazerTaskbarBattery\devices.json`, then restart the widget. You don't need to build anything.


```json
{
  "devices": [
    {
      "name": "My Mouse", "label": "Mouse", "kind": "mouse", "verified": false, "reportsCharging": true,
      "products": [
        { "pid": "0x00AB", "connection": "Wireless24GHz", "transactionId": "0x1F", "readDelayMs": 60 }
      ]
    }
  ]
}
```

Cable and receiver usually have different PIDs; list both under one device.

| Field | Meaning |
|---|---|
| `pid` | USB product ID (the vendor ID is always `0x1532`) |
| `connection` | `Wired`, `Wireless24GHz` or `Unknown` |
| `transactionId` | ID the device expects in each request: usually `0x1F`, sometimes `0x3F`, `0x9F` or `0xFF` |
| `readDelayMs` | Pause between question and answer |
| `interface` | Optional: only use this USB interface (MI number) |
| `reportsCharging` | `false` for devices with replaceable batteries. If left out, the device is asked. |
| `verified` | `true` only after testing with the real device. This also turns on checksum validation. |

### For everyone

If it works for you, please share it, so that others with the same device don't have to do this again:

1. Fork this repository.
2. Add your device to [devices.json](src/RazerTaskbarBattery.Core/devices.json), in the same format as above.
   Set `verified` to `true` only if you have tested every connection you list, so cable **and** receiver if it has both.
3. Open a pull request and paste your device report into it. The tests run automatically and check the file for mistakes.

You don't need to install any developer tools for this:
[edit the file on GitHub](https://github.com/hamster-fiedel/razer-taskbar-battery/edit/main/src/RazerTaskbarBattery.Core/devices.json),
and it creates the fork for you.

Other improvements are welcome too, for example showing several devices at once. For bigger changes, please open an issue first.
Contributions are published under the license of this project.

## How it works

| Project | Job |
|---|---|
| `Core` | Device map, packet format, response validation |
| `Hardware` | Windows HID access, without third-party packages |
| `Service` | Polling, reconnecting, choosing cable or receiver, device report |
| `Widget` | The taskbar overlay (WPF) |
| `Monitor` | Console tool for developers (`--help`), not installed |

- **Protocol:** 90-byte feature reports; battery is command `0x07/0x80`, charging is `0x07/0x84`. Failed, timed-out or unrelated answers are never shown as a value.
- **Taskbar:** Windows 11 has no supported way to add content to the taskbar. The widget is a borderless window owned by each taskbar, positioned with UI Automation.

## Tested so far

One PC with Windows 11, two monitors at 125% scaling, and a Naga V3 Pro and a Naga Pro on cable and receiver.
Hiding over fullscreen apps was tested too. Not tested yet: Explorer restart, plugging monitors in and out, mixed scaling, the light theme, a PC without Razer Synapse and the untested devices above.

## Develop

```powershell
dotnet test RazerTaskbarBattery.slnx
```

Pushing a tag such as `v1.0.0` builds the ready-made ZIP and creates a draft release.

## License and credits

[GPL-2.0-or-later](LICENSE)

Device IDs, transaction IDs and timings come from [OpenRazer](https://github.com/openrazer/openrazer) (GPL-2.0-or-later).
Many thanks to its contributors for working out and documenting the protocol. OpenRazer is a separate project and is not involved in this one.
