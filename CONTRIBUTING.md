# Contributing

Contributions are published under the [license](LICENSE) of this project. For bigger changes, please open an issue first.

## Add a device

You need the device, but no developer tools.

**1. Get the entry.** Right-click the widget, choose **Report my device…** and follow the steps.
If your device is not listed yet but answers, the report ends with a ready-made entry:

```json
{
  "devices": [
    {
      "name": "YOUR MODEL", "label": "SHORT NAME", "kind": "mouse", "verified": false, "reportsCharging": true,
      "products": [
        { "pid": "0x00AB", "connection": "Wireless24GHz", "transactionId": "0x1F", "readDelayMs": 60 }
      ]
    }
  ]
}
```

Fill in the full name, the short name for the taskbar, and `mouse` or `keyboard`. Leave the technical values as they are.
If there is no entry, open a [device report](https://github.com/hamster-fiedel/razer-taskbar-battery/issues/new?template=device-report.yml) instead.

**2. Try it.** Save the entry as `%LOCALAPPDATA%\RazerTaskbarBattery\devices.json`. The widget picks it up after a few seconds.
Check the percentage, and the charging symbol with the cable plugged in.

**3. Share it.** [Edit devices.json on GitHub](https://github.com/hamster-fiedel/razer-taskbar-battery/edit/main/src/RazerTaskbarBattery.Core/devices.json);
GitHub creates your fork for you. Add only the inner part, from the `{` before `"name"` to its closing `}`, to the list.
Then open a pull request and paste your report into it. The file is checked automatically.

Set `verified` to `true` only if you have tested every connection in the entry, so cable **and** receiver if it has both.
If a device that is already listed works for you, changing its `verified` to `true` is a helpful pull request too.

## Work on the code

You need Windows 11 and the [.NET 11 SDK](https://dotnet.microsoft.com/download). Run these in the repository folder:

```powershell
# Run the tests
dotnet test RazerTaskbarBattery.slnx

# Start the widget. Exit the installed one first (right-click → Exit), because only one can run.
dotnet run --project src\RazerTaskbarBattery.Widget

# Read the battery in the console, without the widget
dotnet run --project src\RazerTaskbarBattery.Monitor -- --once

# Install your own version
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

The code is in `src`. Each folder name starts with `RazerTaskbarBattery.`

| Folder | What it does | Start reading at |
|---|---|---|
| `Core` | Device list and Razer protocol | `devices.json` |
| `Hardware` | Talks to the USB device | |
| `Service` | Reads the battery regularly, reconnects, creates the device report | `BatteryPollingService.cs` |
| `Widget` | Everything you see on the taskbar | `OverlayManager.cs`, `BatteryIcon.cs` |
| `Monitor` | Console tool for testing (`--help`) | |

Please keep in mind:

- The app only reads. It must never change anything on the device.
- If a reading fails, show the last value as old. Never show a guess.
- Add a test if your change can be tested without a device.
