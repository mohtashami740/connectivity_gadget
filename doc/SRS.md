# Software Requirements Specification (SRS)

## Connectivity Gadget

**Version covered:** 1.5.x (current `main` baseline: v1.5.0; pending v1.5.1/v1.5.2 items listed under Roadmap)
**Platform:** Microsoft Windows 10/11 (x64), .NET (WPF)
**Repository:** https://github.com/demon740/connectivity_gadget (`public/csharp-project`)

---

## 1. Introduction

### 1.1 Purpose
This SRS describes the requirements for **Connectivity Gadget**, a lightweight Windows desktop gadget that continuously monitors the connectivity of user-defined remote targets (ICMP hosts or HTTP(S) URLs) and displays per-target connection health as a percentage with a progress bar, pinned to the desktop layer so it survives "Show Desktop" (Win+D).

### 1.2 Product Scope
- A small always-available widget window listing monitored targets with live status.
- A Settings window to add/remove/configure each target independently.
- A system-tray presence with quick actions (Settings, Exit) and version display.
- Persistent configuration across runs.
- Diagnostics logging to support field debugging of window-management behavior.

Out of scope: alerting/notification popups, history charts/graphs, multi-user or networked features, non-Windows platforms.

### 1.3 Definitions & Acronyms
| Term | Meaning |
|---|---|
| ICMP Ping | Network echo request used to test host reachability |
| URL check | HTTP(S) GET request used to test endpoint availability |
| Connection % | Percentage of successful checks within a rolling sample window |
| Window size | Number of most-recent check results considered for the percentage |
| Interval | Seconds between successive checks for a target |
| Timeout | Max milliseconds to wait for a reply before counting a failure |
| WorkerW / Progman | Explorer desktop windows used to host gadget-style windows |
| Topmost | Window style keeping the window above all others |

### 1.4 References
- Repository README (project overview, build instructions)
- Win32 API documentation (`SetParent`, `FindWindowEx`, extended window styles)
- Hardcodet.NotifyIcon.Wpf NuGet package (tray icon)

---

## 2. Overall Description

### 2.1 Product Perspective
Standalone WPF application (`ConnectivityGadget.exe`). The repository also contains an unrelated web viewer (React/Vite/Tailwind under `src/`); this SRS covers only the C# WPF gadget.

### 2.2 Product Functions
1. Monitor one or more remote targets via ICMP ping or HTTP(S) GET.
2. Compute and display a rolling connection percentage per target.
3. Show a color-coded progress bar beside each percentage.
4. Let each target define its own address/mode, interval, window size, and timeout.
5. Persist settings (`settings.json` under `%LOCALAPPDATA%\ConnectivityGadget\`).
6. Live in the system tray with a context menu: Version (display-only), Settings, Exit.
7. Behave as a true desktop gadget: remain visible after Win+D ("Show Desktop").
8. Optional "Always on top" mode (default **off**), configurable in Settings.
9. Write diagnostics logs to `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log`.

### 2.3 User Characteristics
Technical desktop users who want at-a-glance visibility of link/service health. Single local user; no authentication.

### 2.4 Constraints
- Windows-only (uses Win32 interop, registry-free local storage).
- .NET WPF; third-party dependency limited to `Hardcodet.NotifyIcon.Wpf`.
- ICMP requires no elevation on typical networks but may be blocked by firewalls; URL mode is the fallback.
- Hosting in the desktop layer relies on undocumented Explorer behavior (WorkerW spawning via message `0x052C`); must degrade gracefully.

### 2.5 Assumptions & Dependencies
- Windows Explorer (`explorer.exe`) is running (provides Progman/WorkerW).
- Outbound ICMP/HTTP access exists for meaningful results.
- System clock is monotonic enough for interval scheduling.

---

## 3. Specific Requirements

### 3.1 Main Gadget Window (FR-1)
| ID | Requirement | Priority |
|---|---|---|
| FR-1.1 | Display one row per target: address/label, latency text, connection percent (**not loss percent**), and a horizontal progress bar adjacent to the percent value. | Must |
| FR-1.2 | Progress bar color coding: green = 100%, yellow ≥ 80%, red < 80%. | Should |
| FR-1.3 | Check loop ticks every 250 ms; a target is only re-checked when its own next-check deadline has elapsed (per-target cadence). | Must |
| FR-1.4 | Header includes a ⚙ button opening the Settings window. | Must |
| FR-1.5 | Window is borderless/tool-window styled, draggable, width ≈ 340 px. | Should |
| FR-1.6 | Closing/hiding the last target must NOT terminate the app; the app continues in the tray (explicit `ShutdownMode` management). | Must |
| FR-1.7 | Double-clicking the tray icon toggles gadget visibility. | Should |

### 3.2 Target Model & Checks (FR-2)
Each target has exactly four user-definable settings plus identity:

| ID | Setting | Type / Range | Default | Notes |
|---|---|---|---|---|
| FR-2.1 | Address (URL or host/IP) | string | — | `http(s)://` prefixes auto-detect URL mode |
| FR-2.2 | Mode | Auto / Ping / URL | Auto | explicit override supported |
| FR-2.3 | Interval seconds | 1–3600 | 1 | time between checks for this target |
| FR-2.4 | Window size (samples) | 2–600 | 10 | rolling samples used for connection % |
| FR-2.5 | Timeout (ms) | e.g. 250–30000 | 5000 (URL) / 1000 (ping legacy) | per-target disconnect detection (added v1.5.1) |

Check semantics:
- **Ping mode:** ICMP echo; success = any reply within timeout; latency shown in ms.
- **URL mode:** HTTP GET with `ResponseHeadersRead`; success = response status < 500 within timeout; connection latency shown; timeout/failure counts as a failed sample.
- **Connection %** = successful samples ÷ current window size × 100, recomputed after every check.

### 3.3 Settings Window (FR-3)
| ID | Requirement | Priority |
|---|---|---|
| FR-3.1 | Title "Settings"; sized so all controls fit (≥ 540×460, MinWidth/MinHeight set). | Must |
| FR-3.2 | Add control with a **captioned** input ("IP / hostname:") and inline Add button. | Must |
| FR-3.3 | Target list rendered via DataTemplate showing address + live stats (must never show class names such as `ConnectivityGadget.Models.PingTargetViewModel`). | Must |
| FR-3.4 | Per-target editable fields: Interval, Window size, Timeout (v1.5.1). Percent/status values are **not** edited here (removed from Settings per review note #1). | Must |
| FR-3.5 | Buttons: Remove selected, Close — all fully visible and clickable. | Must |
| FR-3.6 | Options section: "Always on top" checkbox (moved out of gadget header per review), applied immediately and persisted, with explanatory tip about Win+D behavior. | Must |
| FR-3.7 | Elegant, well-structured layout: grouped sections, aligned columns, tooltips on numeric fields (v1.5.2 redesign). | Should |

### 3.4 Persistence (FR-4)
| ID | Requirement | Priority |
|---|---|---|
| FR-4.1 | `settings.json` stores `Topmost` flag and structured `TargetList` entries (address/mode/interval/window/timeout). | Must |
| FR-4.2 | Legacy plain-string `Targets` list is read for migration; defaults applied on load, never written back in old format. | Must |
| FR-4.3 | Invalid/corrupt settings file falls back to defaults without crashing. | Must |

### 3.5 System Tray (FR-5)
| ID | Requirement | Priority |
|---|---|---|
| FR-5.1 | Tray icon present (app.ico, multi-size 16/32/48). | Must |
| FR-5.2 | Right-click menu: **Version X.Y.Z** (disabled, display-only, read from assembly), **Settings** (opens Settings window), **Exit** (saves settings, shuts down). | Must |
| FR-5.3 | Tooltip shows "Connectivity Gadget vX.Y.Z". | Should |
| FR-5.4 | Bumping `<Version>` in csproj automatically updates all displayed versions. | Must |

### 3.6 Desktop-Gadget Behavior — Win+D (FR-6) *(most contested requirement; see §5 decisions)*
| ID | Requirement | Priority |
|---|---|---|
| FR-6.1 | With "Always on top" **off**, pressing Win+D must not hide/minimize the gadget. | Must |
| FR-6.2 | Implementation approach: host the gadget as a child of a desktop-layer **WorkerW** window (children of the desktop layer are outside explorer's minimize-all set). Set `WS_EX_APPWINDOW` and clear `WS_EX_TOOLWINDOW` **before** `SetParent` so DWM keeps rendering the hosted window. | Must |
| FR-6.3 | Never parent into Progman itself; use only a WorkerW (spawned via `WM_SPAWN_WORKERW` 0x052C to Progman, then enumerated). | Must |
| FR-6.4 | If WorkerW hosting fails, fall back to bottom-Z pinning (best effort) and log the failure — do not enter retry loops. | Should |
| FR-6.5 | Re-attach automatically if the host window is destroyed (e.g., explorer restart) detected via Z-order/style messages, guarded against re-entrancy. | Must |
| FR-6.6 | Enabling "Always on top" detaches cleanly back to a normal top-level topmost window; Exit/close detaches first to avoid orphaned windows. | Must |
| FR-6.7 | No flooding of diagnostics log: state dumps rate-limited; pin logic idempotent. | Must |

### 3.7 Diagnostics & Logging (FR-7)
| ID | Requirement | Priority |
|---|---|---|
| FR-7.1 | Session log at `%LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log` with timestamped entries: session start (version, OS), window attach/host events, Win+D detections, failures. | Must |
| FR-7.2 | Low-level keyboard hook detects Win+D for logging/self-healing; installed and removed with the app lifetime. | Should |
| FR-7.3 | Key confirmatory log lines: `DoAttach: hosted in WorkerW 0x… visible=True iconic=False`. | Should |

### 3.8 Non-Functional Requirements (NFR)
| ID | Requirement |
|---|---|
| NFR-1 | Lightweight: idle CPU < ~1% with ≤ 20 targets at 1 s intervals; memory footprint typical of a small WPF app. |
| NFR-2 | UI responsiveness preserved during checks (async I/O, no blocking calls on UI thread). |
| NFR-3 | Build warning-free (`dotnet build` clean; CS0169 unused-field warnings removed). |
| NFR-4 | Versioning scheme MAJOR.MINOR.PATCH; feature → minor, fix → patch. |
| NFR-5 | Graceful degradation: firewall-blocked ping/URL simply reports low %, never crashes. |
| NFR-6 | All user-visible strings and numbers localized-ready (currently English). |

---

## 4. Data Model

```
AppConfig
 ├─ Topmost : bool (default false)
 └─ TargetList : List<TargetConfig>

TargetConfig
 ├─ Address : string          (host/IP or full URL)
 ├─ Mode : string             ("", "ping", "url"; empty = auto-detect)
 ├─ IntervalSeconds : int     (1–3600, default 1)
 ├─ WindowSize : int          (2–600, default 10)
 └─ TimeoutMs : int           (per-target, added v1.5.1; default 5000)

PingTargetViewModel (runtime)
 ├─ Host, LatencyText, StatusColor
 ├─ ConnectionPercent : double (rolling success %)
 ├─ NextCheckUtc : DateTime    (per-target schedule)
 └─ sample ring buffer sized by WindowSize
```

Storage file: `%LOCALAPPDATA%\ConnectivityGadget\settings.json` (System.Text.Json).

---

## 5. Decision Log (from development history)

| # | Decision | Rationale / Outcome |
|---|---|---|
| D1 | Show **connection %** instead of loss %, with adjacent progress bar | User request; clearer "good news" metric |
| D2 | Topmost becomes a user option, default **off** | True gadget UX prefers desktop layer |
| D3 | Settings ListBox uses explicit DataTemplate | Fixed raw class-name rendering bug |
| D4 | Tray via `Hardcodet.NotifyIcon.Wpf` + generated multi-res `app.ico` | Reliable WPF tray support; menu = Version/Settings/Exit |
| D5 | App shutdown mode managed explicitly; tray Exit is the only real quit | Removing all targets previously killed the app |
| D6 | Version single-sourced from csproj `<Version>`, surfaced in tray menu/tooltip | Manual bumps: 1.3.0 → 1.5.0 |
| D7 | **Win+D strategy evolution:** detect-and-undo (v1.3.4–1.3.9) → prevent-by-desktop-hosting (v1.4.1+) | Detection failed because modern explorer minimizes without interceptable messages; canonical gadget technique is WorkerW child hosting |
| D8 | Bug lessons codified: correct `FindWindow` class-vs-title args (v1.3.7); guard pin re-entrancy loops (v1.3.8); minimized windows still report `IsWindowVisible==true` (v1.3.9); `SetParent`'d WS_POPUP windows need `WS_EX_APPWINDOW` or DWM stops painting (v1.4.3); never parent into Progman, only WorkerW (v1.4.4) | Each was a root cause found via diagnostics logs |
| D9 | Checks dispatch per target: ICMP vs HttpClient; success = reply / status < 500 | Supports both host and service monitoring |
| D10 | Structured `TargetConfig` persistence with legacy-list migration | Backward compatibility with pre-1.5 settings |
| D11 | Percent display removed from Settings; info text rearranged; per-target Timeout added (4 settings per target) | Review notes on v1.5.0 |
| D12 | Workflow: every change ships as PR → squash-merge to `main`; branch cleanup after merge; PAT revoked after each session | Repo hygiene + security (tokens were shared in chat twice — revocation repeatedly flagged) |
| D13 | Verification limitation accepted: sandbox is Linux/no .NET SDK, so builds run on the user's Windows machine; fixes validated via code inspection + user-run diagnostics logs | Explains repeated iteration cycles on Win+D |

---

## 6. Known Issues & Roadmap

| Item | Status |
|---|---|
| v1.5.1 — per-target Timeout, Settings info-text rearrangement, remove percent from Settings | Implemented in workspace; push/merge to GitHub was unreliable — **verify on origin/main before release** |
| v1.5.2 — Settings window visual redesign (grouped sections, captions, tooltips) | Requested; implementation pending confirmation |
| Win+D hiding persists on some Windows builds (user reported through v1.4.2 era; v1.4.3/v1.4.4 target it) | Needs final field confirmation on user's Windows 11 26300 build; rely on `gadget.log` evidence |
| Future ideas | Configurable thresholds/colors, per-target pause, startup-with-Windows option, latency sparkline |

---

## 7. Acceptance Criteria (release checklist)
1. `dotnet build` completes with zero errors/warnings.
2. Tray menu shows correct version matching csproj.
3. Add target as IP (ping) and as URL → both show live % + colored bars.
4. Change interval/window/timeout on target A → target B unaffected.
5. Remove all targets → app still alive in tray; Exit quits cleanly and saves settings.
6. "Always on top" off → press Win+D → gadget remains visible; log shows successful WorkerW hosting.
7. Restart app → all targets and options restored from `settings.json` (including migrated legacy lists).
