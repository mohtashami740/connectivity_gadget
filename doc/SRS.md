# Software Requirements Specification (SRS)

## Connectivity Gadget

**Version covered:** 1.14.0 (Git tag `v1.14.0`); first released version: 1.9.0
**Platform:** Microsoft Windows 10/11 (x64), .NET 10 (WPF)
**Repository:** https://github.com/mohtashami740/connectivity_gadget (source in `src/`)

This document describes the behavior implemented in the current source code. It is not a roadmap: only existing functionality is specified.

---

## 1. Introduction

### 1.1 Purpose
This SRS describes **Connectivity Gadget**, a lightweight Windows desktop gadget that continuously checks user-defined targets (ICMP hosts or HTTP(S) URLs) and shows per-target latency and a rolling connection percentage with a progress bar.

### 1.2 Product Scope
- A small gadget window listing monitored targets with live status.
- A Settings window listing the targets (New / Edit / Delete) and the options, and a New/Edit target window.
- An optional click action per target (a command such as `putty -ssh %s`), run by double-clicking the target on the gadget.
- A system-tray icon with quick actions.
- An About window with version, build date/time and repository address.
- Persistent configuration across runs.
- An optional diagnostics log for window-management behavior (Win+D handling), off by default.

Out of scope: alert/notification popups, history charts, configurable color thresholds (colors are fixed fractions of each target's timeout), network or multi-user features, non-Windows platforms.

### 1.3 Definitions & Acronyms
| Term | Meaning |
|---|---|
| ICMP ping | Network echo request used to test host reachability |
| URL check | HTTP(S) GET request used to test endpoint availability |
| Sample | The success/failure result of one check |
| Window size | Maximum number of most-recent samples kept per target |
| Connection % | Successful samples ÷ samples currently kept × 100 |
| Interval | Seconds between the starts of successive checks of a target |
| Timeout | Milliseconds a single check may take before it counts as a failure; the status colors are fractions of it |
| Click action | Optional command line run when a target is double-clicked on the gadget |
| Progman / WorkerW / SHELLDLL_DefView | Explorer windows that make up the desktop layer |
| Topmost | Window style keeping the window above all non-topmost windows |

### 1.4 References
- `README.md` (overview, build instructions)
- Win32 API documentation (`SetParent`, `SetWindowPos`, `SetWindowsHookEx`, window styles)
- Hardcodet.NotifyIcon.Wpf (tray icon library)

---

## 2. Overall Description

### 2.1 Product Perspective
Standalone WPF application `ConnectivityGadget.exe`, built from `src/ConnectivityGadget.csproj`.

### 2.2 Product Functions
1. Check one or more targets via ICMP ping or HTTP(S) GET.
2. Show latency and a status LED per target, colored by latency relative to the target's timeout.
3. Compute and show a rolling connection percentage with a color-coded progress bar.
4. Per-target alias (display name), mode, interval, window size, timeout and click action, edited in a New/Edit window.
5. Persist settings in `%APPDATA%\ConnectivityGadget\settings.json`.
6. Run in the system tray with a context menu (About, Settings, Exit).
7. Desktop-gadget behavior: stay visible after Win+D when "Always on top" is off.
8. Optional "Always on top" mode (default **off**).
9. Optional interval countdown line under each target (default **off**).
10. Optionally (default **off**, Settings → Options) write a diagnostics log to `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log`.
11. Allow only a single running instance.
12. Show an About window with version, build date/time and repository address.
13. Run a target's click action when it is double-clicked on the gadget.

### 2.3 User Characteristics
Technical desktop users who want at-a-glance visibility of network/service health. Single local user; no authentication.

### 2.4 Constraints
- Windows only (Win32 interop).
- .NET 10 WPF; the only third-party dependency is `Hardcodet.NotifyIcon.Wpf` 2.0.1.
- ICMP may be blocked by firewalls; URL mode can be used instead.
- Desktop-layer hosting relies on undocumented Explorer window structure and must degrade gracefully.

### 2.5 Assumptions & Dependencies
- Windows Explorer (`explorer.exe`) is running.
- Outbound ICMP/HTTP access exists for meaningful results.

---

## 3. Specific Requirements

### 3.1 Application Lifetime (FR-0)
| ID | Requirement |
|---|---|
| FR-0.1 | Only one instance may run, enforced by the named mutex `ConnectivityGadgetSingleInstance`. A second instance shows "Connectivity Gadget is already running.", creates no gadget window and exits. |
| FR-0.2 | Only the instance that acquired the mutex releases it on exit. |
| FR-0.3 | `ShutdownMode` is `OnExplicitShutdown`: hiding or closing windows never ends the process; only tray **Exit** quits. |

### 3.2 Gadget Window (FR-1)
| ID | Requirement |
|---|---|
| FR-1.1 | Borderless, transparent-background window (rounded dark panel), width 340 px, height sized to content, not resizable, not shown in the taskbar, draggable with the left mouse button (press and drag anywhere). |
| FR-1.2 | Header "Connectivity" with a ⚙ button that opens the Settings window. |
| FR-1.3 | One row per target: status LED, display name (the target's alias if defined, otherwise its address), latency text, a 50 px progress bar and the connection percentage text. When there are no targets, the gadget stays visible and shows "No targets. Click ⚙ to add an IP, host name or URL." |
| FR-1.4 | LED color after a successful check, as a share of the target's timeout: **green** below 10 %, **yellow** 10 % to below 30 %, **dark yellow** 30 % to below 70 %, **orange** from 70 % up to the timeout. A check slower than the timeout is a failure: **red**, latency text `Timeout`. Gray before the first check and after the address or mode was edited. Example for a 200 ms timeout: green < 20 ms, yellow < 60 ms, dark yellow < 140 ms, orange ≤ 200 ms. |
| FR-1.5 | Connection bar and text color: green = 100 %, yellow ≥ 80 %, red < 80 %. |
| FR-1.6 | The window carries `WS_EX_TOOLWINDOW` and `WS_EX_NOACTIVATE` (not in Alt+Tab, does not take focus). |
| FR-1.7 | **Interval countdown** (global option *Show interval countdown*, default off): when enabled, each target row shows a 2 px line under its content. The line is full when a check of that target starts and shrinks linearly to zero at *check start + interval*. Its color is the target's status-dot color (FR-1.4), i.e. the result of the last completed check (gray before the first result); it changes when a new result arrives. If the interval ends while a check is still running, the line stays empty until the next check starts. A faint track shows the full length. The animation is limited to 20 frames per second and does not run while the option is off. |
| FR-1.8 | **Mouse on a target row:** a double-click runs the target's click action (FR-2.10), if one is defined; without an action it does nothing. Press and drag moves the gadget; a single click does nothing else. Targets are edited only in the Settings window (FR-3.4). Rows with a click action show a hand cursor; the row tooltip shows the address and, if defined, "Double-click: <action>". |
| FR-1.9 | **Summary window:** a right-click on a target row opens a window with the totals of that target, updated live: **Sent** (completed checks), **Received** (successful checks), **Loss** (failed checks in percent of sent, one decimal), **Jitter** (average absolute latency difference between successive successful checks, in ms; failed checks in between are skipped) and **Elapsed time** (DD:HH:MM:SS) since the gadget was started, the target was added or the last reset. Loss and jitter show "–" while there is no data. There is one Summary window; a right-click on another target switches it. It closes when its target is deleted. |
| FR-1.10 | **Reset** in the Summary window sets the totals and the elapsed time of that target to zero, without confirmation. The connection percentage is not affected. Changing the address or mode of a target also resets its totals. The totals are not saved. |

### 3.3 Targets and Checks (FR-2)
Each target has an address and these settings (edited in the New/Edit window, FR-3.7, opened from the Settings window):

| ID | Setting | Range | Default | Notes |
|---|---|---|---|---|
| FR-2.1 | Address | string | — | Host/IP, or URL starting with `http://` / `https://` |
| FR-2.1a | Alias | string, trimmed | empty | Optional display name shown on the gadget instead of the address; empty = show the address. Does not affect checks. |
| FR-2.2 | Mode | Auto / Ping / URL | Auto | Auto = URL if the address starts with `http(s)://`, otherwise Ping |
| FR-2.3 | Interval (s) | 1–3600 | 5 (ping) / 30 (URL) | Seconds between check starts |
| FR-2.4 | Intervals in window (samples) | 2–600 | 10 | Number of recent checks used for the connection % |
| FR-2.4a | Timeout (ms) | 50–30000 | 200 (ping) / 600 (URL) | Also the reference for the status colors (FR-1.4) |
| FR-2.4b | Click action | command line, trimmed | empty | Optional; see FR-2.10 |

Check semantics:

| ID | Requirement |
|---|---|
| FR-2.5 | **Ping mode:** the target's timeout limits the **whole** check: a host name is first resolved to an address (first IPv4 address, else the first address) with the timeout as deadline, then the ICMP echo is sent to that address with the time remaining. An IP address is pinged directly. A name that does not resolve, or does not resolve in time, is a failure. Success = reply status `Success`; latency = round-trip time of the echo. |
| FR-2.6 | **URL mode:** HTTP GET (`ResponseHeadersRead`, redirects followed, no cookies, User-Agent `ConnectivityGadget/X.Y.Z`) cancelled after the target's timeout. Success = a response with status code < 500; latency = time to response headers. Timeouts, DNS/connection/TLS errors count as failures. |
| FR-2.7 | **Scheduling:** a scheduler loop ticks every 250 ms and starts a check for every target that is not already being checked and whose next-check time has passed. The next-check time is set to *start of check + interval* before the check runs. At most one check per target runs at a time; if a check takes longer than the interval, the next one starts right after it finishes. Changing a target's interval applies to the current cycle immediately: the next check becomes due one new interval after the current cycle started (at once if that time has passed), which is also where the countdown line (FR-1.7) ends. |
| FR-2.8 | **Connection %:** after each check the result is appended to the target's sample window, the oldest samples beyond the window size are dropped, and the percentage = successful ÷ kept samples × 100 (integer). |
| FR-2.9 | Sample history belongs to each target instance: deleting and re-adding an address, or listing the same address twice, never shares or inherits history. Changing a target's address or mode clears its history and displayed status and checks it right away; a result of a check started under the previous address or mode is discarded. Changing interval, window size or timeout keeps the history. |
| FR-2.10 | **Click action:** the command line is expanded — `%s` → the address, `%a` → the alias (the address if no alias is set), `%%` → `%`; any other `%` is kept. The first word (or a leading `"quoted"` part) is the program, the rest is passed to it as arguments. It is started through the Windows shell (`UseShellExecute`), so programs found via `PATH` / App Paths, documents and URLs work, and console programs get their own window. Shell features need `cmd /c …`. If it cannot be started, a warning shows the expanded command and the error. Start attempts and failures are written to `gadget.log` while the diagnostics log is on (FR-7). |

### 3.4 Settings Window (FR-3)
| ID | Requirement |
|---|---|
| FR-3.1 | Title "Settings", 940×720, minimum 900×580, centered on the gadget, opened modally. Light gray background with a page title and subtitle, and two white rounded "card" sections: **Monitored targets** and **Options**; a footer with **About** (left) and **Close** (right). The look (palette, cards, rounded fields and buttons) is shared with the New/Edit window via `Styles/DialogStyles.xaml`. |
| FR-3.2 | **Monitored targets** card: title with a target-count badge and the buttons **New** (primary), **Edit** and **Delete** (red text); Edit and Delete are disabled while no row is selected. A column header row (Address, Alias, Latency, Connection, Interval, Window, Timeout, Click action) is aligned with fixed-width columns in the rows. The table is **read-only**; each row shows LED, address with a mode badge, alias, latency, slim connection bar with %, interval (`N s`), window, timeout (`N ms`) and the click action (monospace). Long texts are trimmed with an ellipsis (full text in the tooltip). Rows highlight on hover; the selected row has a tinted background and a blue left accent. The first row is selected when the window opens. With no targets, the card shows "No targets yet. Click New to add an IP address, host name or URL." A hint below the table explains double-click editing. |
| FR-3.3 | **New** opens the New target window (FR-3.7); on OK the target is appended, selected and settings are saved. |
| FR-3.4 | **Edit**, double-clicking a row, or Enter on the selected row opens the Edit window for the selected target; on OK the changes apply immediately and settings are saved. |
| FR-3.5 | **Delete** (or the Delete key) asks "Delete target "<name>"?" (Yes/No, default No; the address is added when an alias is shown). On Yes the target is removed, the next row is selected and settings are saved. Deleting the last target leaves the gadget visible with the empty-state hint (FR-1.3). |
| FR-3.6 | **Options** card: **Always on top** checkbox, initialized from the gadget's state, applied immediately and saved, with a description that leaving it off keeps the gadget visible after Win+D; and **Show interval countdown** checkbox (FR-1.7), initialized from the gadget's state, applied immediately and saved; and **Write diagnostics log** checkbox (FR-7), initialized from the gadget's state, applied immediately and saved, with a description that shows the log file path, and an **Open log** button next to it, which opens `gadget.log` with the default app — while logging is off this is the log of an earlier run, if one exists; if there is no file it says that logging is off, or that no file exists yet. Footer: **About** opens the About window (FR-8); **Close** closes the window (also Esc). |
| FR-3.6a | **Start with Windows** (Options card, off by default): stored for the current user in the registry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `ConnectivityGadget`), shared with the installer. Shown as on only if the entry starts this copy of the program and is not switched off in Task Manager. |
| FR-3.6b | **Show settings file** (Options card): saves the settings and opens `settings.json` with the program that opens `.txt` files, or Notepad if there is none. The gadget does not read changes made while it is running and overwrites them; the window explains how to edit the file. |
| FR-3.7 | **New / Edit target window** (title "New target" / "Edit target", 560 px wide, height sized to content, modal, centered on the Settings window). Cards: **Target** (Address, Alias (optional), Mode Auto / Ping / URL), **Checking** (Interval (s), Intervals in window, Timeout (ms), and a live **status colors** legend showing the latency limits of each color for the entered timeout) and **Action on double-click (optional)** (monospace field with help on `%s`, `%a`, `%%` and an example). Buttons **OK** (default) and **Cancel** (Esc). New targets start with Mode Auto and the ping defaults; editing starts with the target's values (Mode shows Auto when the stored mode equals the auto-detected one). Only one New/Edit window can be open at a time. |
| FR-3.8 | **Defaults follow the mode:** when the effective mode changes (address typed in Auto mode, or the Mode box), the interval and timeout are set to the new mode's defaults (FR-2.3, FR-2.4a) if they still hold the previous mode's defaults; values the user changed are kept. |
| FR-3.9 | **Validation:** the address is required; in URL mode it must be an absolute `http://` or `https://` URL; in ping mode it must not be a URL nor contain spaces or `/`. Interval 1–3600, window 2–600 and timeout 50–30000 must be whole numbers in range. Each problem is shown in red under its field (the "address required" message only after something was typed in the Address box, so a new, empty window shows no error), and **OK** is disabled until all fields are valid. |

### 3.5 Persistence (FR-4)
| ID | Requirement |
|---|---|
| FR-4.1 | `%APPDATA%\ConnectivityGadget\settings.json` (System.Text.Json, indented) stores `WindowLeft`, `WindowTop`, `WindowWidth`, `Topmost`, `ShowIntervalCountdown` (default false; missing in older files = false), `EnableDiagnosticLog` (default false; missing in older files = false) and `TargetList` (each: `Address`, `Alias`, `Mode`, `IntervalSeconds`, `WindowSize`, `TimeoutMs`, `ClickAction`). A missing or 0 `IntervalSeconds` / `TimeoutMs` means the mode default; a missing `ClickAction` means none. Saved values of existing targets are kept on upgrade (the new defaults apply to new targets and to the default targets of a fresh install). |
| FR-4.2 | On load: if `TargetList` is present it is used as is, **including an empty list** (no targets). If it is absent, a legacy plain-string `Targets` list is migrated. If neither exists, defaults `8.8.8.8` and `1.1.1.1` (ping, mode defaults) are used. The legacy list is never written back. |
| FR-4.3 | A missing or corrupt file falls back to defaults without crashing. |
| FR-4.4 | Settings are saved when a target is added (New → OK), edited (Edit → OK) or deleted, when Always on top, Show interval countdown or Write diagnostics log changes, when the Settings window closes, on tray Exit, and when the gadget window closes. |

### 3.6 System Tray (FR-5)
| ID | Requirement |
|---|---|
| FR-5.1 | A tray icon (a green circle drawn at runtime) is shown with tooltip `Connectivity Gadget vX.Y.Z`. `app.ico` (16/32/48 px) is the executable's icon. |
| FR-5.2 | Context menu: **About** (opens the About window, FR-8), **Settings** (opens the Settings window, or brings it to the front if already open), **Exit** (saves settings, removes the keyboard hook, disposes the tray icon, quits). (The former *Open diagnostics log…* item was removed in 1.12.1; the log is opened from Settings → Options → **Open log**, FR-3.6.) |
| FR-5.3 | Double-clicking the tray icon opens the Settings window, the same as the **Settings** menu item. If Settings is already open it is brought to the front; a second Settings window is never opened. |
| FR-5.4 | All displayed versions (tray tooltip, About window, log) come from `<Version>` in the csproj (assembly version). |

### 3.7 Desktop-Gadget Behavior / Win+D (FR-6)
| ID | Requirement |
|---|---|
| FR-6.1 | With Always on top **off**, the gadget stays visible after Win+D. Two mechanisms are used: desktop hosting (FR-6.2) where possible, otherwise desktop-state tracking (FR-6.4). The first hosting attempt is deferred until the application is idle after the window is created. |
| FR-6.2 | **Hosting:** find a top-level, **visible** `WorkerW` that owns a `SHELLDLL_DefView` child, `SetParent` the gadget into it, change `WS_POPUP` to `WS_CHILD`, and keep the same screen position. `WS_EX_TOOLWINDOW`/`WS_EX_NOACTIVATE` are kept. |
| FR-6.3 | The gadget is never parented into `Progman` itself (Show desktop toggles Progman's visibility). |
| FR-6.4 | **Fallback (no suitable WorkerW):** the gadget is placed directly above the window showing the desktop icons (below all normal windows). A WinEvent hook on foreground changes raises it to topmost (without activation) while `Progman` or a `WorkerW` is the foreground window, and returns it above the desktop icons as soon as any other window becomes the foreground window. A second WinEvent hook on minimize of this process's windows immediately restores the gadget without activating it. |
| FR-6.5 | **Retries without blocking:** no sleeps or polling loops on the UI thread. Hosting is retried once per second for up to 5 s after a failed first attempt, and again on Win+D, on Explorer restart (`TaskbarCreated` message), when the gadget is shown again, and when Always on top is turned off. Only the first consecutive hosting failure is logged. |
| FR-6.6 | **Host check:** while hosted, at most once per second on a window-position change, the gadget verifies that its parent is still the host and that the host exists and is visible. Otherwise it detaches (deferred, outside the message handler) and re-hosts; hidden WorkerWs are never selected, so it cannot loop on the same hidden host — it uses the fallback instead. Attach/detach are guarded against re-entrancy. |
| FR-6.7 | **Win+D keyboard hook:** a low-level keyboard hook detects Win+D. If hosted, the event is only logged. Otherwise hosting is retried and, 400 ms later, the gadget un-minimizes itself if needed and re-evaluates the desktop state (FR-6.4). |
| FR-6.8 | Turning Always on top **on** detaches the gadget to a top-level `WS_POPUP` window at the same screen position and makes it topmost; the fallback tracking is inactive in this mode. Turning it off re-attaches. Closing the window detaches first and removes the WinEvent hooks. |

### 3.8 Diagnostics & Logging (FR-7)
| ID | Requirement |
|---|---|
| FR-7.0 | The log is written only while the option **Write diagnostics log** (Settings → Options, FR-3.6) is on; it is **off by default**. While it is off nothing is written and no log file is created or changed (an existing file from an earlier run is left in place). The setting is applied before anything else at startup and takes effect immediately when toggled: turning it on starts logging with a line recording that, the current hosting mode and a window state dump; turning it off writes a final line and closes the file. |
| FR-7.1 | Log file `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log`, recreated at the first write of each run (turning logging on again in the same run appends), lines prefixed with time (ms) and thread id. |
| FR-7.2 | Logged events include: session start (version, OS, 64-bit), WinEvent hook installation, window state dumps (styles, visibility, minimized, rect, Z-order position) before/after attach and after Always on top changes, attach/detach results (e.g. `DoAttach: hosted in WorkerW 0x… visible=True iconic=False`), the first hosting failure, host lost/hidden re-hosts, fallback raise/lower and self-restore events, Explorer restarts, Win+D detections, Exit. |
| FR-7.3 | The keyboard hook is installed when the gadget window is created and removed on tray Exit, whether or not logging is on (the Win+D handling, FR-6, depends on it). It never blocks or throws into the hook chain. |

### 3.9 About Window (FR-8)
| ID | Requirement |
|---|---|
| FR-8.1 | Opened from the tray menu item **About** and from the **About** button in the Settings window footer. Modal, owned by the window it was opened from (Settings if open, else the gadget), not shown in the taskbar. If it is already open, it is brought to the front instead of opening a second one. |
| FR-8.2 | Same visual style as the Settings window: light background, white rounded card with an app badge, the name "Connectivity Gadget" and a one-line description, then **Version** (from `<Version>`), **Built** (compile date/time in local time, `yyyy-MM-dd HH:mm:ss`), **Source** (the Git commit the program was built from: "commit" + short 7-character hash as a link to that commit in the repository, full hash in the tooltip; "unknown (not built from a Git checkout)" otherwise) and **Repository** (clickable link that opens in the default browser). **OK** closes it (also Enter/Esc). |
| FR-8.3 | The compile time is embedded at build time as assembly metadata `BuildTimeUtc` (UTC, refreshed on every build); the repository address comes from `<RepositoryUrl>` in the csproj, embedded as assembly metadata `RepositoryUrl`. If the build time is missing, "unknown" is shown. |
| FR-8.4 | The source revision is read from the assembly's informational version (`X.Y.Z+<commit>`), which the .NET SDK fills from the Git checkout (`IncludeSourceRevisionInInformationalVersion`, Source Link). The GitHub workflows pass the built commit explicitly (`-p:SourceRevisionId=<commit>`). Pull-request builds report GitHub's temporary merge commit of the PR. |

### 3.10 Non-Functional Requirements (NFR)
| ID | Requirement |
|---|---|
| NFR-1 | Lightweight: low idle CPU and a memory footprint typical of a small WPF app. Animations on the gadget are frame-rate limited (FR-1.7). |
| NFR-2 | Network checks are asynchronous, and window management never sleeps or polls on the UI thread. |
| NFR-3 | The project builds with `dotnet build` without errors or warnings; the PR build check (REL-1) verifies compilation automatically. |
| NFR-4 | Versioning MAJOR.MINOR.PATCH; feature → minor, fix → patch. |
| NFR-5 | Unreachable or firewall-blocked targets are reported as failures (low %), never crash the app. |

---

## 4. Data Model

```
AppConfig                            (settings.json)
 ├─ WindowLeft, WindowTop : double   (default 100, 100)
 ├─ WindowWidth : double             (default 340)
 ├─ Topmost : bool                   (default false)
 ├─ ShowIntervalCountdown : bool     (default false)
 ├─ EnableDiagnosticLog : bool       (default false)
 ├─ TargetList : List<TargetConfig>? (null = never saved)
 └─ Targets : List<string>?          (legacy, read only)

TargetConfig
 ├─ Address : string                 (host/IP or full URL)
 ├─ Alias : string                   (optional display name; "" = show address)
 ├─ Mode : string                    ("ping", "url"; empty = auto-detect)
 ├─ IntervalSeconds : int            (0 = mode default: ping 5, url 30)
 ├─ WindowSize : int                 (default 10)
 ├─ TimeoutMs : int                  (0 = mode default: ping 200, url 600)
 └─ ClickAction : string             (optional command; "" = none)

PingTargetViewModel (runtime only)
 ├─ Host, Alias, DisplayName (alias or host), ClickAction, ToolTipText
 ├─ Mode, IntervalSeconds (1–3600), WindowSize (2–600), TimeoutMs (50–30000)
 ├─ StatusColor, GlowEffect, LatencyText
 ├─ ConnectionPercent, ConnectionText, LossColor (bar/text color)
 ├─ NextCheckUtc : DateTime          (scheduler)
 ├─ CycleStartUtc : DateTime         (last check start; countdown line)
 ├─ IsChecking : bool                (one check at a time)
 ├─ Generation : int                 (bumped on address/mode change; stale results dropped)
 └─ Samples : Queue<bool>            (rolling window, per instance)
```

---

## 5. Design Decisions

| # | Decision | Rationale |
|---|---|---|
| D1 | Show connection % (not loss %) with an adjacent progress bar | Clearer "good news" metric |
| D2 | Always on top is an option, default off | A desktop gadget belongs in the desktop layer |
| D3 | Settings list uses an explicit DataTemplate | Fixed raw class-name rendering |
| D4 | Tray via `Hardcodet.NotifyIcon.Wpf` | Reliable WPF tray support |
| D5 | Explicit shutdown; tray Exit is the only real quit | Removing all targets previously killed the app |
| D6 | Version single-sourced from csproj `<Version>` | No manual version strings |
| D7 | Win+D: prevent by desktop hosting rather than detect-and-undo, with the keyboard-hook restore only as a fallback | Explorer minimizes windows without interceptable messages; hosting is the classic gadget technique |
| D8 | Never parent into Progman; only into a WorkerW owning `SHELLDLL_DefView`. No `WM_SPAWN_WORKERW` (0x052C) and no `WS_EX_APPWINDOW` change | Parenting into Progman made the gadget invisible; the spawn message does not produce a host on current Windows builds |
| D9 | Ping vs HTTP checks per target; HTTP success = status < 500 | Supports both host and service monitoring |
| D10 | Structured `TargetConfig` persistence with legacy-list migration; an empty saved list is respected | Backward compatibility; removing all targets must persist |
| D11 | Next check scheduled before the check runs, one check in flight per target, history stored per target instance | Prevents overlapping checks from skewing the percentage and cross-target history leaks |
| D12 | Main window created in `App.OnStartup` after the single-instance check (no `StartupUri`) | A second instance must not create a window or release a mutex it does not own |
| D13 | Fallback Win+D handling by desktop-state tracking (WinEvent foreground/minimize hooks) instead of periodic re-hosting attempts | The default Windows 11 layout has no host WorkerW; periodic attempts blocked the UI thread and could loop on a hidden host |
| D14 | Empty gadget stays visible with a hint instead of hiding | A hidden gadget looked like the app had disappeared and newly added targets stayed invisible |
| D15 | Per-target timeout, applied via a per-request cancellation token (HttpClient itself never times out) | Different targets need different disconnect detection |
| D16 | Optional per-target alias used only for display; the address stays the check target and is shown as a tooltip | Friendly names for long URLs/IPs without losing the real address |
| D17 | Settings window restyled with cards, column headers and custom control templates; since 1.11.0 the styles live in `Styles/DialogStyles.xaml`, shared with the New/Edit window | A cleaner, consistent look for all dialogs without affecting the gadget's own styles |
| D18 | Interval countdown as a thin line under each row (not a second bar), colored like the status dot, restarted at check start, animated with a frame-rate-limited WPF animation, off by default | Shows check rate and last state without crowding the row; the transparent gadget window is redrawn on the CPU, so continuous animation must be cheap and optional |
| D19 | Ping checks resolve the host name themselves with the target's timeout as deadline and ping the resolved address with the remaining time | `Ping.SendPingAsync(hostName)` does not include name resolution in its timeout; a non-existent name on a domain network stalled a 1 s target for 3–4 s at intervals (most likely whenever Windows' cached "name not found" answer expired) |
| D20 | About window replaces the disabled "Version" tray item; build time and repository URL are embedded as assembly metadata from the csproj | .NET does not record the compile time; one source of truth for version, build time and repository address |
| D21 | Releases built and published by GitHub Actions on merge to `main` when the csproj version has no tag yet; small framework-dependent single-file exe; PR build check | Releases follow the normal PR/merge flow; GitHub compiles on its own Windows machines; a ~1–2 MB download is preferred over a ~70 MB self-contained exe; build errors surface before merge |
| D22 | Targets are created and changed only in a New/Edit window; the Settings table is read-only | One place with validation and mode-dependent defaults instead of inline cells that applied half-typed values |
| D23 | Status colors as fractions of each target's timeout (10 / 30 / 70 %) instead of fixed 50 / 100 ms limits | "Slow" depends on the target: 50 ms is fast for a web request but slow for a LAN host |
| D24 | Click action on double-click on the gadget; editing only in the Settings window | The whole gadget is a drag handle, so a single click cannot run anything reliably; a double-click is deliberate and cannot be triggered by a drag (1.11.0 ran the action on single click and opened Edit on double-click; changed in 1.11.1 on user feedback) |
| D25 | Click action started via the Windows shell with the first word as program; no implicit `cmd` | GUI and console programs both work and get their own window; no hidden shell windows; shell features stay available via `cmd /c` |
| D26 | Lower timeout limit 50 ms; defaults 200 ms (ping) / 600 ms (URL), interval 5 s / 30 s | Requested defaults for fast detection; the timeout covers the name lookup (ping) and connection setup (URL), so slow lookups or first HTTPS connections can need a larger value |
| D27 | Diagnostics log optional and off by default (since 1.12.0); the keyboard hook keeps running when it is off | The log is only needed for troubleshooting Win+D; by default the app writes no files besides its settings. The hook drives Win+D handling, not just logging |
| D28 | Per-user Inno Setup installer besides the zip; settings are kept on uninstall | Start menu shortcut, uninstaller and silent installation for winget without administrator rights |
| D29 | The settings file is opened with the `.txt` program, not the `.json` one | `.json` files often belong to a browser or to no program |
| D30 | Installer takes the start at sign-in from the registry, not from the choice of the previous installation | An upgrade must not undo the setting made in the app |

---

## 6. Known Issues

| Item | Description |
|---|---|
| Win+D relies on undocumented Explorer behavior | Hosting and the fallback (FR-6) depend on Explorer's window structure and foreground behavior, which differ between Windows builds; behavior must be confirmed per build using `gadget.log` (turn on *Write diagnostics log*). Confirmed on Windows 11 build 26300 (fallback mode): the gadget stays visible after Win+D and drops behind application windows when they are restored. |
| Desktop click raises the gadget (fallback mode) | Clicking the empty desktop makes it the foreground window, so the gadget is raised above the desktop until another window becomes active — the same as after Win+D. |
| Tight default timeouts | With the 200 ms (ping) / 600 ms (URL) defaults, a slow name lookup or the first HTTPS connection to a distant server can count as a failure; raise the target's timeout if a reachable target shows red. |
| Explorer restart while hosted | If Explorer is restarted while the gadget is hosted inside its WorkerW, Windows may destroy the gadget window together with its host; the app must then be restarted. |

---

## 7. Acceptance Criteria
1. `dotnet build` completes with zero errors and warnings.
2. The tray tooltip and the About window show the version from the csproj.
3. Starting a second instance shows the "already running" message and exits without error; the first instance keeps running.
4. Adding an IP (ping) and a URL both show live latency, % and colored bars.
5. With an unreachable URL (interval 1 s), the target's percentage drops by one sample per completed check (no burst of failures). Changing the target's timeout changes how long each failed check takes.
6. Changing interval/window on target A does not affect target B; deleting and re-adding an address starts from an empty history.
7. Removing all targets leaves the gadget visible with the empty-state hint; after Exit and restart, no targets are loaded (defaults are not restored).
8. Exit quits cleanly and saves settings; restart restores position, Always on top, Show interval countdown, Write diagnostics log and targets including aliases, timeouts and click actions (legacy `Targets` lists are migrated).
9. With Always on top off, after Win+D the gadget is visible, and (with *Write diagnostics log* on) `gadget.log` shows either successful WorkerW hosting or the fallback raise/self-restore messages. Activating another window afterwards puts the gadget back behind it.
10. Dragging the gadget while it is not hosted causes no UI stalls, and (with logging on) `gadget.log` contains no repeated once-per-second hosting messages.
11. With *Show interval countdown* on, each row's line refills at every check and empties over the target's interval, in the status-dot color; turning it off hides the lines; the setting survives a restart. It is off on first run.
12. A non-existent host name with interval 1 s and timeout 1000 ms fails at a steady once-per-second rhythm, with no multi-second pauses.
13. Tray **About** and the Settings **About** button open the About window showing the csproj version, the build time of the running build, the source commit (link opens that commit) and the repository link (opens the browser); a second click brings the open window to the front.
14. **New** opens an empty New target window with interval 5, window 10, timeout 200; typing an `https://` address switches interval/timeout to 30 / 600 unless they were changed. OK is disabled for an empty address or out-of-range numbers, with a message under the field. **Edit** / double-click opens the selected target with its values; **Delete** asks for confirmation. The Settings table cannot be edited directly.
15. With timeout 200 ms, a 15 ms reply is green, 40 ms yellow, 100 ms dark yellow, 180 ms orange; a timeout is red. The New/Edit window's legend shows < 20 / < 60 / < 140 / ≤ 200 ms.
16. A target with click action `putty -ssh %s` starts PuTTY for its address when it is double-clicked on the gadget; a single click or dragging the gadget does not start it, and the gadget never opens the Edit window. Double-clicking a row in the Settings window opens Edit. An action whose program does not exist shows a warning with the expanded command.
17. Settings from 1.10.0 are loaded unchanged (intervals and timeouts are kept; no click actions).
18. On a fresh install, or with settings from 1.11.x, *Write diagnostics log* is off and no `gadget.log` is written (an old file stays unchanged; Win+D handling still works). Turning it on creates/updates `gadget.log` at once (Open log shows the "turned on" line); turning it off stops writing; the setting survives a restart.
19. A right-click on a target opens its Summary window with live values; **Reset** sets them to zero and leaves the connection percentage unchanged.
20. *Start with Windows* starts the gadget at the next sign-in; an upgrade with the installer keeps the setting and uninstalling removes the entry.
21. *Show settings file* opens `settings.json` in the default text editor.

---

## 8. Release History

| Version | Date | Git tag | Notes |
|---|---|---|---|
| 1.9.0 | 2026-12-02 | `v1.9.0` | **First released version.** Gadget with ping/URL checks, aliases, per-target interval/window/timeout, card-style Settings window with inline editing, interval countdown, About window, Win+D handling and automated releases. Earlier version numbers (up to 1.8.0) were development builds and were not released (see 8.1). |
| 1.10.0 | 2026-12-02 | `v1.10.0` | About window shows the source revision (Git commit); workflows on current GitHub action versions. |
| 1.11.0 | 2026-12-03 | `v1.11.0` | New/Edit target window; Settings with New / Edit / Delete and a read-only table; per-target click action; status colors relative to the timeout (green / yellow / dark yellow / orange / red); new defaults (ping 5 s / 200 ms, URL 30 s / 600 ms), minimum timeout 50 ms. |
| 1.11.1 | 2026-12-03 | `v1.11.1` | Fix: double-clicking a target on the gadget runs its click action (instead of opening Edit); single click no longer runs it. Targets are edited only in Settings. |
| 1.12.0 | 2026-12-06 | `v1.12.0` | Diagnostics log is optional (Settings → Options → *Write diagnostics log*), off by default; *Open log* button in Settings. |
| 1.12.1 | 2026-12-06 | `v1.12.1` | Tray menu: *Open diagnostics log…* removed (the log is opened with *Open log* in Settings). |
| 1.13.0 | 2026-12-27 | `v1.13.0` | Per-user installer with optional start at sign-in; .NET 10 instead of .NET 8 (out of support). |
| 1.14.0 | 2026-12-28 | `v1.14.0` | Summary window per target with reset; *Start with Windows* and *Show settings file* in Settings; upgrades keep the start at sign-in setting. |

### 8.1 Development History
How the product reached its current state (each step was implemented, reviewed by the user on Windows and merged through a pull request):

| Step | Version | Summary |
|---|---|---|
| 1 | ≤ 1.8.0 | Code review against README and SRS; fixes for overlapping checks (one check in flight per target, next check scheduled before it runs), per-instance sample history, the app quitting when the last target was removed (explicit shutdown, empty-state hint), single-instance mutex handling and a corrupt-settings fallback; per-target timeout; README and SRS rewritten to describe only existing behavior. |
| 2 | ≤ 1.8.0 | Win+D: desktop hosting in a `WorkerW` plus the fallback desktop-state tracking (WinEvent hooks, no UI-thread polling); confirmed on Windows 11 build 26300 using `gadget.log`. Tray double-click opens Settings; Settings layout fixed. |
| 3 | ≤ 1.8.0 | Per-target alias shown on the gadget; Settings window redesigned with cards and column headers; optional interval countdown line (off by default, 20 fps animation). |
| 4 | ≤ 1.8.0 | Fix for multi-second stalls of non-existent host names (the name lookup is now bounded by the timeout); About window (version, build time, repository) replacing the tray *Version* item. |
| 5 | 1.9.0 | First release; GitHub Actions build check on PRs and automatic releases of a small framework-dependent exe on merge. |
| 6 | 1.10.0 | Source revision (Git commit) in the About window; workflow action versions updated. |
| 7 | 1.11.0 | New/Edit target window with validation and mode-dependent defaults; New / Edit / Delete in a read-only Settings table; click action per target; status colors relative to the timeout; new defaults. |
| 8 | 1.11.1 | Click action moved to double-click on the gadget; editing only in Settings; README screenshots (renderings of the window layouts). |
| 9 | 1.12.0 / 1.12.1 | Diagnostics log made optional and off by default, with an *Open log* button in Settings; the tray *Open diagnostics log…* item removed. |
| 10 | 1.13.0 | Per-user installer, tested automatically on every pull request; move to .NET 10; preparation for winget (`doc/winget.md`). |
| 11 | 1.14.0 | Summary window (right-click on a target), *Start with Windows*, *Show settings file*. |

### 8.2 Build and Release Process
| ID | Requirement |
|---|---|
| REL-1 | Every pull request into `main` is compiled on a GitHub-hosted Windows machine (`.github/workflows/build.yml`); the built program is attached to the run as an artifact. A failed build is visible on the PR before merging. |
| REL-2 | Every push to `main` runs `.github/workflows/release.yml`: it reads `<Version>` from the csproj and, if no release `vX.Y.Z` exists, compiles the app and publishes a GitHub release tagged `vX.Y.Z` on that commit, marked as latest. If the version is unchanged, nothing is released. If the build fails, no release is created. |
| REL-3 | The portable release asset is `ConnectivityGadget-vX.Y.Z-win-x64.zip` containing a framework-dependent single-file `ConnectivityGadget.exe` (`dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:SourceRevisionId=<commit>`); it requires the .NET 10 Desktop Runtime (x64). The executable is not code-signed. |
| REL-4 | Release notes are taken from `doc/release-notes/vX.Y.Z.md` if that file exists, otherwise generated by GitHub. |
| REL-5 | Workflows use current major versions of the GitHub actions (`actions/checkout@v7`, `actions/setup-dotnet@v6`, `actions/upload-artifact@v7`), which run on Node.js 24. |
| REL-6 | Each release also contains `ConnectivityGadget-vX.Y.Z-win-x64-setup.exe` (Inno Setup, `installer/ConnectivityGadget.iss`): installs per user without administrator rights, with Start menu shortcut, uninstaller and optional start at sign-in (off by default). An upgrade closes a running gadget; a silent upgrade starts it again. Uninstalling closes the gadget and keeps the settings. |
| REL-7 | If the secret `WINGET_TOKEN` is set, each new release is submitted to winget with `wingetcreate update`; otherwise this step is skipped. |
