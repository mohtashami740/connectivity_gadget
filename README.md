# Connectivity Gadget

A small Windows desktop gadget (C# / WPF, .NET 10) that continuously checks the reachability of user-defined targets — hosts/IPs via ICMP ping or web endpoints via HTTP(S) GET — and shows the live latency and a rolling connection percentage for each one.

## Screenshots

**Gadget** — status dot (colored relative to each target's timeout), alias or address, latency, connection % and the optional interval countdown line:

<img src="doc/images/gadget.png" alt="Gadget window" width="400">

**Settings** — read-only target table with **New**, **Edit** and **Delete**, and the options:

<img src="doc/images/settings.png" alt="Settings window" width="940">

**Summary** — right-click a target on the gadget for its totals:

<img src="doc/images/summary.png" alt="Summary window" width="324">

**New target / Edit target** — all settings of one target, a live legend of the status colors for the entered timeout, and the optional double-click action:

<img src="doc/images/new-target.png" alt="New target window" width="420"> <img src="doc/images/edit-target.png" alt="Edit target window" width="420">

The Settings and Summary pictures are captures of the running program with sample targets; the others are renderings of the window layouts, on Windows these use the Segoe UI font and native drop-down styles.

## Features

- **Borderless, semi-transparent gadget window** (≈ 340 px wide), draggable anywhere (press and drag), hidden from the taskbar and Alt+Tab.
- **One row per target** (or a hint to add targets when the list is empty) showing:
  - a status LED colored by latency **relative to the target's timeout**: green < 10 %, yellow 10–30 %, dark yellow 30–70 %, orange 70 % up to the timeout, red on timeout/failure (for a 200 ms timeout: < 20 / < 60 / < 140 / ≤ 200 ms);
  - the target's **alias** if one is defined, otherwise its address, and the last latency (or `Timeout`); the tooltip shows the address and the click action (run by double-click);
  - a **connection percentage** with a progress bar: green = 100 %, yellow ≥ 80 %, red < 80 %.
- **Two check modes**, auto-detected from the address or chosen explicitly:
  - **Ping** — ICMP echo; the timeout covers the host-name lookup and the echo together;
  - **URL** — HTTP GET (`http://` / `https://`); any response with status < 500 counts as success.
- **Per-target settings**: address, optional alias (display name on the gadget), mode, check interval (1–3600 s, default 5 s for ping, 30 s for URL), number of intervals in the window (2–600 checks, default 10), timeout (50–30000 ms, default 200 ms for ping, 600 ms for URL) and an optional **click action**. The connection % is the share of successful checks among the last *window* checks; a check slower than the timeout counts as a failure.
- **Click action** (optional): a command run when the target is **double-clicked** on the gadget, e.g. `putty -ssh %s` or `mstsc /v:%s`. `%s` is replaced by the address, `%a` by the alias (the address if there is no alias), `%%` by `%`. The first word is the program (found via `PATH`), the rest its arguments; use `cmd /c …` for shell commands. A single click or dragging never runs the action; targets are edited in the Settings window.
- **Summary window** (right-click on a target on the gadget): checks **sent** and **received**, **loss** in percent, **jitter** (average latency difference between successive replies) and the **elapsed time** (DD:HH:MM:SS) since the gadget was started or the last **Reset**. It updates live and is not saved; *Reset* does not change the connection % on the gadget.
- **Settings window** (⚙ button or tray menu): a read-only table of the targets (status, address and mode, alias, latency, connection, interval, window, timeout, click action) with the buttons **New**, **Edit** and **Delete** (Edit and Delete need a selected row; double-click or Enter edits, the Delete key deletes, deleting asks for confirmation), and *Options* (**Start with Windows**, **Always on top**, **Show interval countdown**, **Write diagnostics log** with an *Open log* button, and **Show settings file**, which opens `settings.json` in the default text editor).
- **New / Edit target window**: address, alias, mode (Auto / Ping / URL), interval, intervals in window, timeout with a live legend of the color limits, and the click action. Switching between ping and URL switches the interval and timeout defaults unless you changed them. Invalid input is explained under the field and OK stays disabled until it is fixed.
- **About window** (tray *About* or the *About* button in Settings): version, build date/time, source revision (the Git commit it was built from, linked to GitHub) and repository link.
- **System tray icon** with tooltip `Connectivity Gadget vX.Y.Z` and a menu: *About*, *Settings*, *Exit*. Double-clicking the icon opens the Settings window (or brings it to the front if it is already open). The app keeps running in the tray until *Exit* is chosen.
- **Interval countdown** (optional, off by default; *Settings → Options*): a thin line under each target that is full when a check starts and empties at the end of the target's interval, colored like the status dot (the color of the last result).
- **Desktop-gadget mode** (Always on top **off**, the default): the gadget stays on the desktop and remains visible after Win+D ("Show desktop"):
  - where Explorer provides a desktop `WorkerW` window, the gadget is hosted inside it, so Win+D does not hide it;
  - otherwise (typical on Windows 11) it sits just above the desktop icons, is raised above the desktop while the desktop is the active window (as after Win+D), drops back as soon as another window becomes active, and immediately un-minimizes itself if Explorer minimizes it.
- **Single instance** — starting a second copy shows "Connectivity Gadget is already running."
- **Persistent settings** — window position/width, *Always on top*, *Show interval countdown*, *Write diagnostics log* and the target list (address, alias, mode, interval, window size, timeout, click action).
- **Diagnostics log** (optional, **off by default**; *Settings → Options → Write diagnostics log*): records window-management events (attach/detach, Win+D detection, click actions) for troubleshooting. The *Open log* button next to the option opens it. While it is off nothing is written.

Default targets on first run: `8.8.8.8` and `1.1.1.1` (ping, 5 s interval, 200 ms timeout).

> The default timeouts are tight on purpose (fast detection). The ping timeout also covers the host-name lookup and the URL timeout the connection setup, so if a reachable target shows red, raise its timeout.

## Releases

| Version | Date | Notes |
| --- | --- | --- |
| [1.14.0](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.14.0) | 2026-12-28 | Summary window per target (right-click); *Start with Windows* and *Show settings file* in Settings. |
| [1.13.0](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.13.0) | 2026-12-27 | Installer (per user, optional start at sign-in); needs the .NET 10 Desktop Runtime. |
| [1.12.1](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.12.1) | 2026-12-06 | Tray menu item *Open diagnostics log…* removed; use *Open log* in Settings. |
| [1.12.0](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.12.0) | 2026-12-06 | Diagnostics log is optional and off by default (*Settings → Options*); *Open log* button. |
| [1.11.1](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.11.1) | 2026-12-03 | Fix: double-click on a target on the gadget runs its click action instead of opening Edit. |
| [1.11.0](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.11.0) | 2026-12-03 | New/Edit target window and New / Edit / Delete in Settings; click action per target; status colors relative to the timeout; new defaults. |
| [1.10.0](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.10.0) | 2026-12-02 | About window shows the source revision (Git commit); workflows on current GitHub action versions. |
| [1.9.0](https://github.com/mohtashami740/connectivity_gadget/releases/tag/v1.9.0) | 2026-12-02 | First released version. |

### Download and run

1. Install the free **.NET 10 Desktop Runtime (x64)** if it is not installed yet: <https://dotnet.microsoft.com/download/dotnet/10.0> (".NET Desktop Runtime 10.0.x", Windows x64).
2. From the [Releases page](https://github.com/mohtashami740/connectivity_gadget/releases), either
   - run `ConnectivityGadget-vX.Y.Z-win-x64-setup.exe`: installs for the current user (no administrator rights) with a Start menu shortcut, an uninstaller and an optional *Start when I sign in to Windows*; or
   - extract `ConnectivityGadget-vX.Y.Z-win-x64.zip` and start `ConnectivityGadget.exe` (no installation).

Uninstalling keeps your settings in `%APPDATA%\ConnectivityGadget`.

The program is a single small `.exe` (framework-dependent, not code-signed), so Windows SmartScreen may show an "unknown publisher" warning on first start (*More info → Run anyway*).

### How releases are made

Builds and releases run automatically on GitHub Actions (Windows build machines):

| Workflow | When | What |
| --- | --- | --- |
| `.github/workflows/build.yml` | Every pull request into `main` | Compiles the app and tests the installer (install, upgrade, uninstall); the built `ConnectivityGadget.exe` and the installer are attached to the run (*Actions* tab → run → *Artifacts*) for testing before merge. |
| `.github/workflows/release.yml` | Every push to `main` (merged PR) | Reads `<Version>` from `src/ConnectivityGadget.csproj`. If the tag `vX.Y.Z` does not exist yet, compiles the app, creates the tag and a GitHub release with the installer and the zipped `.exe`, and submits the version to winget if that is set up ([doc/winget.md](doc/winget.md)). Release notes come from `doc/release-notes/vX.Y.Z.md` if present, otherwise GitHub generates them. If the version was not bumped, nothing is released. |

To publish a new release: bump `<Version>` (and `AssemblyVersion`/`FileVersion`) in the csproj, optionally add `doc/release-notes/vX.Y.Z.md`, and merge into `main`.

## Development history

The app grew in small steps, each reviewed on Windows and merged through a pull request: code review and bug fixes (overlapping checks, per-target history, single instance, settings fallback), Win+D handling (desktop hosting with a fallback, confirmed on Windows 11), aliases, the card-style Settings window, the interval countdown, a fix for DNS stalls, the About window, automated builds and releases (first release 1.9.0), the source revision in About, the New/Edit target window with click actions and timeout-relative colors (1.11.x), and the optional diagnostics log (1.12.x). Details: [SRS §8](doc/SRS.md#8-release-history).

## Requirements

- Windows 10 or 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build
- NuGet dependency: `Hardcodet.NotifyIcon.Wpf` 2.0.1 (restored automatically)

The version number follows MAJOR.MINOR.PATCH (feature → minor, fix → patch).

## Build and run

```bash
cd src
dotnet build -c Release
dotnet run
```

The version shown in the tray and the About window is taken from `<Version>` in `src/ConnectivityGadget.csproj`; the repository link from `<RepositoryUrl>`. The build date/time is stamped automatically on every build, and the source revision (Git commit) is recorded when building from a Git checkout.

## Files written by the app

| File | Content |
| --- | --- |
| `%APPDATA%\ConnectivityGadget\settings.json` | Window position/width, `Topmost`, `ShowIntervalCountdown`, `EnableDiagnosticLog`, `TargetList` (address, alias, mode, interval, window size, timeout, click action). Older files containing a plain `Targets` string list are migrated on load; a missing interval or timeout uses the mode default. Values saved by older versions are kept. A corrupt file falls back to defaults. |
| `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log` | Diagnostics log — only written while *Write diagnostics log* is on (default off); recreated at the start of each run in which logging is on. |

Settings are saved when a target is added, edited or deleted, when *Always on top*, *Show interval countdown* or *Write diagnostics log* is toggled, when the Settings window closes, and on *Exit*.

The running gadget overwrites `settings.json` when it saves. To edit the file by hand: open it with *Show settings file*, choose *Exit* in the tray menu, then change and save the file and start the gadget again.

*Start with Windows* is stored in the registry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `ConnectivityGadget`), not in `settings.json`.

## Project structure

```
.
├── README.md
├── .github/workflows/
│   ├── build.yml                   # Build check for pull requests
│   └── release.yml                 # Automatic tag + release on main
├── doc/
│   ├── SRS.md                      # Software Requirements Specification
│   ├── winget.md                   # How to publish on winget
│   ├── images/                     # Screenshots used in this README
│   └── release-notes/              # Release notes per version (vX.Y.Z.md)
├── installer/
│   ├── ConnectivityGadget.iss      # Inno Setup installer script
│   └── test-installer.ps1          # Install / upgrade / uninstall test (GitHub Actions)
└── src/
    ├── ConnectivityGadget.csproj   # .NET 10 WPF project, version number
    ├── app.ico                     # Application (exe) icon, 16/32/48 px
    ├── App.xaml / App.xaml.cs      # Startup, single-instance mutex, shutdown handling
    ├── AboutWindow.xaml / .cs      # Version, build time, repository link
    ├── MainWindow.xaml / .cs       # Gadget window, tray icon, check scheduler, save/load
    ├── SettingsWindow.xaml / .cs   # Target table (New / Edit / Delete) and options
    ├── SummaryWindow.xaml / .cs    # Totals of one target (right-click)
    ├── TargetEditWindow.xaml / .cs # New / Edit target window with validation
    ├── Controls/
    │   └── IntervalCountdownBar.cs # Animated interval countdown line
    ├── Models/
    │   ├── PingTargetViewModel.cs  # Per-target runtime state and display values
    │   ├── TargetStatistics.cs     # Totals for the Summary window (sent, loss, jitter, ...)
    │   └── TargetConfig.cs         # Persisted target definition, URL auto-detection
    ├── Services/
    │   ├── AppInfo.cs              # Version, build time, repository URL from the assembly
    │   ├── ClickActionRunner.cs    # Expands %s / %a and starts a target's click action
    │   ├── PingService.cs          # ICMP / HTTP checks and rolling connection %
    │   ├── SettingsService.cs      # settings.json load/save and legacy migration
    │   ├── StartupService.cs       # Start with Windows (registry)
    │   ├── TextEditorLauncher.cs   # Opens a file in the default text editor
    │   ├── GadgetWindowHelper.cs   # Desktop hosting / Win+D handling
    │   └── GadgetLog.cs            # Diagnostics log and Win+D keyboard hook
    └── Styles/
        ├── GadgetStyles.xaml       # Gadget styles (icon button)
        └── DialogStyles.xaml       # Look of the Settings and New/Edit windows
```

## Known limitations

- **Win+D handling relies on undocumented Explorer behavior** and has to be confirmed on each Windows build (confirmed working with the fallback mode on Windows 11 build 26300); with *Write diagnostics log* on, `gadget.log` records which mechanism was used (`DoAttach: hosted in WorkerW …` or the fallback messages).
- In the fallback mode, clicking on the empty desktop also raises the gadget above the desktop until another window becomes active (the same thing that happens after Win+D).
- If Explorer is restarted while the gadget is hosted inside its `WorkerW`, Windows may destroy the gadget window together with its host; restart the app in that case.

## License

No license has been specified yet. All rights reserved by the author.

## License

[MIT](LICENSE)
