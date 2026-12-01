# Software Requirements Specification (SRS)

## Connectivity Gadget

**Version covered:** 1.5.1
**Platform:** Microsoft Windows 10/11 (x64), .NET 8 (WPF)
**Repository:** https://github.com/mohtashami740/connectivity_gadget (source in `src/`)

This document describes the behavior implemented in the current source code. It is not a roadmap: only existing functionality is specified.

---

## 1. Introduction

### 1.1 Purpose
This SRS describes **Connectivity Gadget**, a lightweight Windows desktop gadget that continuously checks user-defined targets (ICMP hosts or HTTP(S) URLs) and shows per-target latency and a rolling connection percentage with a progress bar.

### 1.2 Product Scope
- A small gadget window listing monitored targets with live status.
- A Settings window to add, remove and configure targets and to set options.
- A system-tray icon with quick actions.
- Persistent configuration across runs.
- A diagnostics log for window-management behavior (Win+D handling).

Out of scope: alert/notification popups, history charts, configurable thresholds/colors, network or multi-user features, non-Windows platforms.

### 1.3 Definitions & Acronyms
| Term | Meaning |
|---|---|
| ICMP ping | Network echo request used to test host reachability |
| URL check | HTTP(S) GET request used to test endpoint availability |
| Sample | The success/failure result of one check |
| Window size | Maximum number of most-recent samples kept per target |
| Connection % | Successful samples ÷ samples currently kept × 100 |
| Interval | Seconds between the starts of successive checks of a target |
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
2. Show latency and a color-coded status LED per target.
3. Compute and show a rolling connection percentage with a color-coded progress bar.
4. Per-target mode, interval and window size.
5. Persist settings in `%APPDATA%\ConnectivityGadget\settings.json`.
6. Run in the system tray with a context menu (Version, Settings, Exit, Open diagnostics log…).
7. Desktop-gadget behavior: try to stay visible after Win+D when "Always on top" is off.
8. Optional "Always on top" mode (default **off**).
9. Write a diagnostics log to `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log`.
10. Allow only a single running instance.

### 2.3 User Characteristics
Technical desktop users who want at-a-glance visibility of network/service health. Single local user; no authentication.

### 2.4 Constraints
- Windows only (Win32 interop).
- .NET 8 WPF; the only third-party dependency is `Hardcodet.NotifyIcon.Wpf` 2.0.1.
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
| FR-1.1 | Borderless, transparent-background window (rounded dark panel), width 340 px, height sized to content, not resizable, not shown in the taskbar, draggable with the left mouse button. |
| FR-1.2 | Header "Connectivity" with a ⚙ button that opens the Settings window. |
| FR-1.3 | One row per target: status LED, address, latency text, a 50 px progress bar and the connection percentage text. |
| FR-1.4 | LED color after a successful check: green < 50 ms, yellow < 100 ms, orange ≥ 100 ms. After a failed check: red, latency text `Timeout`. Gray before the first check. |
| FR-1.5 | Connection bar and text color: green = 100 %, yellow ≥ 80 %, red < 80 %. |
| FR-1.6 | The window carries `WS_EX_TOOLWINDOW` and `WS_EX_NOACTIVATE` (not in Alt+Tab, does not take focus). |

### 3.3 Targets and Checks (FR-2)
Each target has an address and three settings:

| ID | Setting | Range | Default | Notes |
|---|---|---|---|---|
| FR-2.1 | Address | string | — | Host/IP, or URL starting with `http://` / `https://` |
| FR-2.2 | Mode | Auto / Ping / URL | Auto | Auto = URL if the address starts with `http(s)://`, otherwise Ping |
| FR-2.3 | Interval (s) | 1–3600 (clamped) | 1 | |
| FR-2.4 | Window size (samples) | 2–600 (clamped) | 10 | |

Check semantics:

| ID | Requirement |
|---|---|
| FR-2.5 | **Ping mode:** ICMP echo with a fixed 1000 ms timeout. Success = reply status `Success`; latency = round-trip time. |
| FR-2.6 | **URL mode:** HTTP GET (`ResponseHeadersRead`, redirects followed, no cookies) with a fixed 5000 ms timeout. Success = a response with status code < 500; latency = time to response headers. Timeouts, DNS/connection/TLS errors count as failures. |
| FR-2.7 | **Scheduling:** a scheduler loop ticks every 250 ms and starts a check for every target that is not already being checked and whose next-check time has passed. The next-check time is set to *start of check + interval* before the check runs. At most one check per target runs at a time; if a check takes longer than the interval, the next one starts right after it finishes. |
| FR-2.8 | **Connection %:** after each check the result is appended to the target's sample window, the oldest samples beyond the window size are dropped, and the percentage = successful ÷ kept samples × 100 (integer). |
| FR-2.9 | Sample history belongs to each target instance: removing and re-adding an address, or listing the same address twice, never shares or inherits history. Changing a target's mode clears its history; a result of a check started under the previous mode is discarded. |

### 3.4 Settings Window (FR-3)
| ID | Requirement |
|---|---|
| FR-3.1 | Title "Settings", 640×560, minimum 560×480, centered on the gadget, opened modally. |
| FR-3.2 | Target list (data template, never raw class names) showing per target: LED, address, mode, latency, editable **interval** ("every … s"), editable **window** size, and connection %. Edits apply immediately. |
| FR-3.3 | Add row: caption "Address:", text box, mode combo (Auto / Ping / URL), **Add** button (default button; Enter in the text box also adds). Empty input is ignored. A help text explains ping vs URL detection. |
| FR-3.4 | **Remove selected** removes the selected target; **Close** closes the window (also Esc). |
| FR-3.5 | **Always on top** checkbox, initialized from the gadget's state, applied immediately and saved, with a tip that leaving it off keeps the gadget visible after Win+D. |
| FR-3.6 | Removing the last target saves settings and hides the gadget; the app keeps running in the tray. |

### 3.5 Persistence (FR-4)
| ID | Requirement |
|---|---|
| FR-4.1 | `%APPDATA%\ConnectivityGadget\settings.json` (System.Text.Json, indented) stores `WindowLeft`, `WindowTop`, `WindowWidth`, `Topmost` and `TargetList` (each: `Address`, `Mode`, `IntervalSeconds`, `WindowSize`). |
| FR-4.2 | On load: if `TargetList` is present it is used as is, **including an empty list** (no targets). If it is absent, a legacy plain-string `Targets` list is migrated. If neither exists, defaults `8.8.8.8` and `1.1.1.1` are used. The legacy list is never written back. |
| FR-4.3 | A missing or corrupt file falls back to defaults without crashing. |
| FR-4.4 | Settings are saved when the Settings window closes, when Always on top changes, when the last target is removed, on tray Exit, and when the gadget window closes. |

### 3.6 System Tray (FR-5)
| ID | Requirement |
|---|---|
| FR-5.1 | A tray icon (a green circle drawn at runtime) is shown with tooltip `Connectivity Gadget vX.Y.Z`. `app.ico` (16/32/48 px) is the executable's icon. |
| FR-5.2 | Context menu: **Version X.Y.Z** (disabled, display only), **Settings** (shows the gadget if hidden and opens Settings), **Exit** (saves settings, removes the keyboard hook, disposes the tray icon, quits), **Open diagnostics log…** (opens `gadget.log` with the default app, or reports that it does not exist yet). |
| FR-5.3 | Double-clicking the tray icon toggles gadget visibility. |
| FR-5.4 | All displayed versions come from `<Version>` in the csproj (assembly version). |

### 3.7 Desktop-Gadget Behavior / Win+D (FR-6)
| ID | Requirement |
|---|---|
| FR-6.1 | With Always on top **off**, the gadget tries to host itself in the desktop layer so that Win+D does not hide it. The first attempt is deferred until the application is idle after the window is created. |
| FR-6.2 | Hosting: find a top-level `WorkerW` that owns a `SHELLDLL_DefView` child (first the windows following `Progman` in Z-order, then all top-level windows; up to 10 tries 50 ms apart), `SetParent` the gadget into it, change `WS_POPUP` to `WS_CHILD`, and keep the same screen position. `WS_EX_TOOLWINDOW`/`WS_EX_NOACTIVATE` are kept. |
| FR-6.3 | The gadget is never parented into `Progman` itself (Show desktop toggles Progman's visibility). |
| FR-6.4 | If no suitable WorkerW exists, the gadget is placed at the bottom of the Z-order just above Progman and shown. It retries hosting every second up to 5 times, and afterwards at most once per second when its window position changes. |
| FR-6.5 | While hosted, at most once per second on a window-position change, the gadget checks that its parent is still the host and that the host is visible; otherwise it un-parents itself and re-attaches. Attach/detach are guarded against re-entrancy. |
| FR-6.6 | Win+D safety net: a low-level keyboard hook detects Win+D. If the gadget is not hosted and is minimized or hidden, it restores only itself and retries hosting. If hosted, the event is only logged. |
| FR-6.7 | Turning Always on top **on** detaches the gadget back to a top-level `WS_POPUP` window at the same screen position and makes it topmost. Turning it off re-attaches. Closing the window detaches first. |

### 3.8 Diagnostics & Logging (FR-7)
| ID | Requirement |
|---|---|
| FR-7.1 | Log file `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log`, recreated at each start, lines prefixed with time (ms) and thread id. |
| FR-7.2 | Logged events include: session start (version, OS, 64-bit), window state dumps (styles, visibility, minimized, rect, Z-order position) before/after attach and after Always on top changes, attach/detach results (e.g. `DoAttach: hosted in WorkerW 0x… visible=True iconic=False`), hosting failures, host-lost re-attaches, Win+D detections, Exit. |
| FR-7.3 | The keyboard hook is installed when the gadget window is created and removed on tray Exit. It never blocks or throws into the hook chain. |

### 3.9 Non-Functional Requirements (NFR)
| ID | Requirement |
|---|---|
| NFR-1 | Lightweight: low idle CPU and a memory footprint typical of a small WPF app. |
| NFR-2 | Network checks are asynchronous and do not block the UI thread. |
| NFR-3 | The project builds with `dotnet build` without errors or warnings. |
| NFR-4 | Versioning MAJOR.MINOR.PATCH; feature → minor, fix → patch. |
| NFR-5 | Unreachable or firewall-blocked targets are reported as failures (low %), never crash the app. |

---

## 4. Data Model

```
AppConfig                            (settings.json)
 ├─ WindowLeft, WindowTop : double   (default 100, 100)
 ├─ WindowWidth : double             (default 340)
 ├─ Topmost : bool                   (default false)
 ├─ TargetList : List<TargetConfig>? (null = never saved)
 └─ Targets : List<string>?          (legacy, read only)

TargetConfig
 ├─ Address : string                 (host/IP or full URL)
 ├─ Mode : string                    ("ping", "url"; empty = auto-detect)
 ├─ IntervalSeconds : int            (default 1)
 └─ WindowSize : int                 (default 10)

PingTargetViewModel (runtime only)
 ├─ Host, Mode, IntervalSeconds (1–3600), WindowSize (2–600)
 ├─ StatusColor, GlowEffect, LatencyText
 ├─ ConnectionPercent, ConnectionText, LossColor (bar/text color)
 ├─ NextCheckUtc : DateTime          (scheduler)
 ├─ IsChecking : bool                (one check at a time)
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

---

## 6. Known Issues

| Item | Description |
|---|---|
| Win+D on Windows 11 | The default Windows 11 desktop layout often has no WorkerW owning `SHELLDLL_DefView`, so hosting fails and only the bottom-Z fallback and hook-based restore (FR-6.4, FR-6.6) apply. |
| UI stalls while not hosted | Each failed hosting attempt waits up to 10 × 50 ms on the UI thread, and attempts repeat up to once per second (e.g. while dragging). |
| Re-attach to a hidden host | The host search does not check visibility, so a hidden WorkerW can be re-selected repeatedly by the FR-6.5 check, adding a log line each second. |
| Gadget hidden after removing the last target | Targets added afterwards stay invisible until the tray icon is double-clicked. |
| Fixed timeouts | Ping 1000 ms and URL 5000 ms are not configurable. |
| Unused code | `App.IsTrayActive`, `IntervalText`, `WindowText` and some P/Invoke declarations are unused. |

---

## 7. Acceptance Criteria
1. `dotnet build` completes with zero errors and warnings.
2. The tray tooltip and menu show the version from the csproj.
3. Starting a second instance shows the "already running" message and exits without error; the first instance keeps running.
4. Adding an IP (ping) and a URL both show live latency, % and colored bars.
5. With an unreachable URL (interval 1 s), the target's percentage drops by one sample per completed check (no burst of failures).
6. Changing interval/window on target A does not affect target B; removing and re-adding an address starts from an empty history.
7. Removing all targets keeps the app in the tray; after Exit and restart, no targets are loaded (defaults are not restored).
8. Exit quits cleanly and saves settings; restart restores position, Always on top and targets (legacy `Targets` lists are migrated).
9. With Always on top off, after Win+D the gadget is visible, and `gadget.log` shows either successful WorkerW hosting or the Win+D detection and self-restore.
