# Connectivity Gadget

A small Windows desktop gadget (C# / WPF, .NET 8) that continuously checks the reachability of user-defined targets — hosts/IPs via ICMP ping or web endpoints via HTTP(S) GET — and shows the live latency and a rolling connection percentage for each one.

## Features

- **Borderless, semi-transparent gadget window** (≈ 340 px wide), draggable anywhere, hidden from the taskbar and Alt+Tab.
- **One row per target** showing:
  - a status LED colored by latency: green < 50 ms, yellow < 100 ms, orange ≥ 100 ms, red on timeout/failure;
  - the address and the last latency (or `Timeout`);
  - a **connection percentage** with a progress bar: green = 100 %, yellow ≥ 80 %, red < 80 %.
- **Two check modes**, auto-detected from the address or chosen explicitly:
  - **Ping** — ICMP echo, 1000 ms timeout;
  - **URL** — HTTP GET (`http://` / `https://`), 5000 ms timeout; any response with status < 500 counts as success.
- **Per-target settings**: check interval (1–3600 s, default 1) and window size (2–600 samples, default 10). The connection % is the share of successful checks among the last *window size* checks.
- **Settings window** (⚙ button or tray menu): add targets (Enter or *Add*), choose mode (Auto / Ping / URL), edit interval and window per target, remove the selected target, toggle **Always on top**.
- **System tray icon** with tooltip `Connectivity Gadget vX.Y.Z` and a menu: *Version X.Y.Z* (display only), *Settings*, *Exit*, *Open diagnostics log…*. Double-click toggles the gadget's visibility. The app keeps running in the tray until *Exit* is chosen.
- **Desktop-gadget mode** (Always on top **off**, the default): the window tries to host itself in Explorer's desktop layer so that Win+D ("Show desktop") does not hide it. See [Known limitations](#known-limitations).
- **Single instance** — starting a second copy shows "Connectivity Gadget is already running."
- **Persistent settings** — window position/width, Always on top and the target list.
- **Diagnostics log** of window-management events (attach/detach, Win+D detection).

Default targets on first run: `8.8.8.8` and `1.1.1.1` (ping).

## Requirements

- Windows 10 or 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build
- NuGet dependency: `Hardcodet.NotifyIcon.Wpf` 2.0.1 (restored automatically)

## Build and run

```bash
cd src
dotnet build -c Release
dotnet run
```

The version shown in the tray is taken from `<Version>` in `src/ConnectivityGadget.csproj`.

## Files written by the app

| File | Content |
| --- | --- |
| `%APPDATA%\ConnectivityGadget\settings.json` | Window position/width, `Topmost`, `TargetList` (address, mode, interval, window size). Older files containing a plain `Targets` string list are migrated on load. A corrupt file falls back to defaults. |
| `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log` | Diagnostics log, recreated on each start. |

Settings are saved when the Settings window closes, when *Always on top* is toggled, when the last target is removed, and on *Exit*.

## Project structure

```
.
├── README.md
├── doc/
│   └── SRS.md                      # Software Requirements Specification
└── src/
    ├── ConnectivityGadget.csproj   # .NET 8 WPF project, version number
    ├── app.ico                     # Application (exe) icon, 16/32/48 px
    ├── App.xaml / App.xaml.cs      # Startup, single-instance mutex, shutdown handling
    ├── MainWindow.xaml / .cs       # Gadget window, tray icon, check scheduler, save/load
    ├── SettingsWindow.xaml / .cs   # Target management and options
    ├── Models/
    │   ├── PingTargetViewModel.cs  # Per-target runtime state and display values
    │   └── TargetConfig.cs         # Persisted target definition, URL auto-detection
    ├── Services/
    │   ├── PingService.cs          # ICMP / HTTP checks and rolling connection %
    │   ├── SettingsService.cs      # settings.json load/save and legacy migration
    │   ├── GadgetWindowHelper.cs   # Desktop-layer (WorkerW) hosting for Win+D
    │   └── GadgetLog.cs            # Diagnostics log and Win+D keyboard hook
    └── Styles/
        └── GadgetStyles.xaml       # Shared styles (icon button)
```

## Known limitations

- **Win+D on Windows 11:** desktop hosting needs a `WorkerW` window that owns `SHELLDLL_DefView`. The default Windows 11 desktop layout often has none; the gadget then falls back to placing itself at the bottom of the Z-order and restoring itself after Win+D, which may not always succeed.
- Removing the last target hides the gadget; double-click the tray icon to show it again.
- Ping and URL timeouts are fixed (1000 ms / 5000 ms) and not configurable.

## License

No license has been specified yet. All rights reserved by the author.
