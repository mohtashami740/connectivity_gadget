# Connectivity Gadget

A small Windows desktop gadget (C# / WPF, .NET 8) that continuously checks the reachability of user-defined targets — hosts/IPs via ICMP ping or web endpoints via HTTP(S) GET — and shows the live latency and a rolling connection percentage for each one.

## Features

- **Borderless, semi-transparent gadget window** (≈ 340 px wide), draggable anywhere, hidden from the taskbar and Alt+Tab.
- **One row per target** (or a hint to add targets when the list is empty) showing:
  - a status LED colored by latency: green < 50 ms, yellow < 100 ms, orange ≥ 100 ms, red on timeout/failure;
  - the target's **alias** if one is defined, otherwise its address (hover to see the address), and the last latency (or `Timeout`);
  - a **connection percentage** with a progress bar: green = 100 %, yellow ≥ 80 %, red < 80 %.
- **Two check modes**, auto-detected from the address or chosen explicitly:
  - **Ping** — ICMP echo; the timeout covers the host-name lookup and the echo together;
  - **URL** — HTTP GET (`http://` / `https://`); any response with status < 500 counts as success.
- **Per-target settings**: optional alias (display name on the gadget), check interval (1–3600 s, default 1), window size (2–600 samples, default 10) and timeout (250–30000 ms, default 1000 ms for ping, 5000 ms for URL). The connection % is the share of successful checks among the last *window size* checks; a check slower than the timeout counts as a failure.
- **Settings window** (⚙ button or tray menu), organized in cards: a target table with column headers where alias, interval, window and timeout are edited inline (with live status and a connection bar per row); an *Add target* section (address, optional alias, mode); and *Options* (**Always on top**, **Show interval countdown**). *Remove selected* removes the highlighted row.
- **About window** (tray *About* or the *About* button in Settings): version, build date/time and repository link.
- **System tray icon** with tooltip `Connectivity Gadget vX.Y.Z` and a menu: *About*, *Settings*, *Exit*, *Open diagnostics log…*. Double-clicking the icon opens the Settings window (or brings it to the front if it is already open). The app keeps running in the tray until *Exit* is chosen.
- **Interval countdown** (optional, off by default; *Settings → Options*): a thin line under each target that is full when a check starts and empties at the end of the target's interval, colored like the status dot (green / yellow / orange / red for the last result).
- **Desktop-gadget mode** (Always on top **off**, the default): the gadget stays on the desktop and remains visible after Win+D ("Show desktop"):
  - where Explorer provides a desktop `WorkerW` window, the gadget is hosted inside it, so Win+D does not hide it;
  - otherwise (typical on Windows 11) it sits just above the desktop icons, is raised above the desktop while the desktop is the active window (as after Win+D), drops back as soon as another window becomes active, and immediately un-minimizes itself if Explorer minimizes it.
- **Single instance** — starting a second copy shows "Connectivity Gadget is already running."
- **Persistent settings** — window position/width, *Always on top*, *Show interval countdown* and the target list (address, alias, mode, interval, window size, timeout).
- **Diagnostics log** of window-management events (attach/detach, Win+D detection).

Default targets on first run: `8.8.8.8` and `1.1.1.1` (ping).

## Releases

| Version | Date | Notes |
| --- | --- | --- |
| [1.9.0](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.9.0) | 2026-12-02 | First released version. |

Releases are published as Git tags (`vX.Y.Z`) on the [Releases page](https://github.com/mohtashami740/connectivity_gadget/releases). No prebuilt binaries are attached; build a release from its tag:

```bash
git clone https://github.com/mohtashami740/connectivity_gadget.git
cd connectivity_gadget
git checkout v1.9.0
cd src
dotnet build -c Release
```

## Requirements

- Windows 10 or 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build
- NuGet dependency: `Hardcodet.NotifyIcon.Wpf` 2.0.1 (restored automatically)

The version number follows MAJOR.MINOR.PATCH (feature → minor, fix → patch).

## Build and run

```bash
cd src
dotnet build -c Release
dotnet run
```

The version shown in the tray and the About window is taken from `<Version>` in `src/ConnectivityGadget.csproj`; the repository link from `<RepositoryUrl>`. The build date/time is stamped automatically on every build.

## Files written by the app

| File | Content |
| --- | --- |
| `%APPDATA%\ConnectivityGadget\settings.json` | Window position/width, `Topmost`, `ShowIntervalCountdown`, `TargetList` (address, alias, mode, interval, window size, timeout). Older files containing a plain `Targets` string list are migrated on load; a missing timeout uses the mode default. A corrupt file falls back to defaults. |
| `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log` | Diagnostics log, recreated on each start. |

Settings are saved when the Settings window closes, when *Always on top* or *Show interval countdown* is toggled, when a target is removed, and on *Exit*.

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
    ├── AboutWindow.xaml / .cs      # Version, build time, repository link
    ├── MainWindow.xaml / .cs       # Gadget window, tray icon, check scheduler, save/load
    ├── SettingsWindow.xaml / .cs   # Target management and options
    ├── Controls/
    │   └── IntervalCountdownBar.cs # Animated interval countdown line
    ├── Models/
    │   ├── PingTargetViewModel.cs  # Per-target runtime state and display values
    │   └── TargetConfig.cs         # Persisted target definition, URL auto-detection
    ├── Services/
    │   ├── AppInfo.cs              # Version, build time, repository URL from the assembly
    │   ├── PingService.cs          # ICMP / HTTP checks and rolling connection %
    │   ├── SettingsService.cs      # settings.json load/save and legacy migration
    │   ├── GadgetWindowHelper.cs   # Desktop hosting / Win+D handling
    │   └── GadgetLog.cs            # Diagnostics log and Win+D keyboard hook
    └── Styles/
        └── GadgetStyles.xaml       # Shared styles (icon button)
```

## Known limitations

- **Win+D handling relies on undocumented Explorer behavior** and has to be confirmed on each Windows build (confirmed working with the fallback mode on Windows 11 build 26300); `gadget.log` records which mechanism was used (`DoAttach: hosted in WorkerW …` or the fallback messages).
- In the fallback mode, clicking on the empty desktop also raises the gadget above the desktop until another window becomes active (the same thing that happens after Win+D).
- If Explorer is restarted while the gadget is hosted inside its `WorkerW`, Windows may destroy the gadget window together with its host; restart the app in that case.

## License

No license has been specified yet. All rights reserved by the author.
