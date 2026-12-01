using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ConnectivityGadget.Services
{
    /// <summary>
    /// Makes a WPF window behave like a desktop gadget that survives Win+D
    /// ("Show desktop") while "Always on top" is off.
    ///
    /// Primary mechanism — desktop hosting (classic Sidebar-gadget technique):
    ///   Find a VISIBLE WorkerW window that owns SHELLDLL_DefView (the desktop
    ///   icon layer) and re-parent the gadget into it. Children of the desktop
    ///   layer are not minimized by "Show desktop". We NEVER parent into
    ///   Progman itself: "Show desktop" toggles Progman, which hides its
    ///   children (v1.4.1–1.4.3 regression).
    ///
    /// Fallback — desktop-state tracking (used when no such WorkerW exists,
    /// e.g. the default Windows 11 layout):
    ///   * Normally the gadget sits directly above the desktop icon window in
    ///     the Z-order (bottom of the normal windows).
    ///   * A WinEvent hook watches the foreground window. When the desktop
    ///     (Progman / WorkerW) becomes the foreground window — which is what
    ///     "Show desktop" does — the gadget is temporarily made topmost so it
    ///     stays visible over the desktop. As soon as any other window becomes
    ///     the foreground window, the gadget drops back to the bottom.
    ///   * A second WinEvent hook catches the gadget itself being minimized
    ///     and restores it immediately without activating it.
    ///
    /// Nothing here blocks the UI thread: no sleeps, no polling loops. Hosting
    /// is retried only on specific events (startup retries, Win+D, explorer
    /// restart via "TaskbarCreated", window shown again, Topmost turned off).
    /// </summary>
    public class GadgetWindowHelper : IDisposable
    {
        // ---- P/Invoke -----------------------------------------------------
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hWnd);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter,
            string? lpszClass, string? lpszWindow);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string lpString);
        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);
        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);
        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const long WS_POPUP = 0x80000000L;
        private const long WS_CHILD = 0x40000000L;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private static readonly IntPtr HWND_TOPMOST = new(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new(-2);
        private static readonly IntPtr HWND_BOTTOM = new(1);

        private const uint GW_HWNDPREV = 3;
        private const int SW_SHOWNOACTIVATE = 4;
        private const int SW_SHOWNA = 8;

        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const int OBJID_WINDOW = 0;

        private const int WM_WINDOWPOSCHANGED = 0x0047;

        // ---- state ----------------------------------------------------------
        private readonly Window _window;
        private HwndSource? _source;
        private IntPtr _workerw = IntPtr.Zero;
        private bool _attached;            // currently parented into WorkerW
        private bool _inProgress;          // re-entrancy guard
        private int _attachFailures;       // consecutive failures (log only the first)
        private bool _desktopRaised;       // fallback: temporarily topmost over the desktop
        private DispatcherTimer? _retryTimer;
        private DateTime _lastSanityCheck = DateTime.MinValue;
        private readonly uint _taskbarCreatedMsg;

        // WinEvent hooks (delegates kept in fields so the GC never collects them).
        private WinEventDelegate? _winEventProc;
        private IntPtr _foregroundHook = IntPtr.Zero;
        private IntPtr _minimizeHook = IntPtr.Zero;

        // Remembered screen position so attach/detach round-trips keep the
        // gadget exactly where the user dragged it.
        private double _screenLeft, _screenTop;

        public GadgetWindowHelper(Window window)
        {
            _window = window;
            _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
        }

        /// <summary>True when the gadget is hosted in the desktop layer.</summary>
        public bool IsAttached => _attached;

        private IntPtr Handle => new WindowInteropHelper(_window).Handle;

        /// <summary>Call from the window's OnSourceInitialized.</summary>
        public void Attach()
        {
            IntPtr handle = Handle;
            if (handle == IntPtr.Zero) return;

            // Tool window + no-activate: keeps the gadget out of Alt+Tab and
            // prevents it from stealing focus — standard widget behavior.
            int exStyle = GetWindowLong(handle, GWL_EXSTYLE);
            SetWindowLong(handle, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

            _screenLeft = _window.Left;
            _screenTop = _window.Top;

            _source = HwndSource.FromHwnd(handle);
            _source?.AddHook(WndProc);

            // Shown again while not hosted (e.g. via the tray): try once more.
            _window.IsVisibleChanged += (_, e) =>
            {
                if ((bool)e.NewValue && !_attached && !_window.Topmost)
                    DoAttach();
            };

            InstallWinEventHooks();
            GadgetLog.WinKeyDPressed += OnWinKeyD;

            // Defer the first attach until layout/DWM have settled.
            _window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() =>
                {
                    if (!_window.Topmost) DoAttach();
                    if (!_attached && !_window.Topmost) RetryAttachLater();
                }));
        }

        // ---- WinEvent hooks (fallback desktop-state tracking) ---------------

        private void InstallWinEventHooks()
        {
            _winEventProc = WinEventCallback;

            // Foreground changes anywhere on the desktop.
            _foregroundHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);

            // Minimize of windows of THIS process only (our gadget).
            _minimizeHook = SetWinEventHook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZESTART,
                IntPtr.Zero, _winEventProc, (uint)Environment.ProcessId, 0, WINEVENT_OUTOFCONTEXT);

            GadgetLog.Write($"WinEvent hooks installed (foreground=0x{_foregroundHook.ToInt64():X} minimize=0x{_minimizeHook.ToInt64():X})");
        }

        private void WinEventCallback(IntPtr hook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != OBJID_WINDOW) return;
            try
            {
                // Out-of-context hooks are delivered on this (UI) thread; queue
                // the work so we never re-enter window management from inside
                // the callback.
                if (eventType == EVENT_SYSTEM_FOREGROUND)
                    _window.Dispatcher.BeginInvoke(new Action(() => UpdateDesktopState(hwnd)));
                else if (eventType == EVENT_SYSTEM_MINIMIZESTART && hwnd == Handle)
                    _window.Dispatcher.BeginInvoke(new Action(RestoreIfMinimized));
            }
            catch { /* never throw from a hook */ }
        }

        /// <summary>
        /// Fallback mode only: raise the gadget above the desktop while the
        /// desktop is the foreground window ("Show desktop"), drop it back to
        /// the bottom as soon as another window becomes active.
        /// </summary>
        private void UpdateDesktopState(IntPtr foreground)
        {
            IntPtr handle = Handle;
            if (handle == IntPtr.Zero || _attached || _window.Topmost || !_window.IsVisible) return;
            if (foreground == IntPtr.Zero || foreground == handle) return;

            bool desktopShown = IsDesktopWindow(foreground);
            if (desktopShown && !_desktopRaised)
            {
                _desktopRaised = true;
                if (IsIconic(handle)) ShowWindow(handle, SW_SHOWNOACTIVATE);
                SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                GadgetLog.Write("Desktop became foreground (Show desktop) -> gadget raised above desktop");
            }
            else if (!desktopShown && _desktopRaised)
            {
                _desktopRaised = false;
                SetWindowPos(handle, HWND_NOTOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                PinAboveDesktop(handle);
                GadgetLog.Write("Other window became foreground -> gadget back above desktop layer");
            }
        }

        /// <summary>Restores the gadget (without activating it) if it was minimized.</summary>
        private void RestoreIfMinimized()
        {
            IntPtr handle = Handle;
            if (handle == IntPtr.Zero || _window.Topmost || !_window.IsVisible) return;
            if (!IsIconic(handle) && _window.WindowState != WindowState.Minimized) return;

            ShowWindow(handle, SW_SHOWNOACTIVATE);
            if (_window.WindowState == WindowState.Minimized)
                _window.WindowState = WindowState.Normal;
            GadgetLog.Write("Gadget was minimized -> restored");

            // If the desktop is what is showing now, stay visible above it.
            UpdateDesktopState(GetForegroundWindow());
        }

        private static bool IsDesktopWindow(IntPtr hwnd)
        {
            string cls = ClassNameOf(hwnd);
            return cls == "Progman" || cls == "WorkerW";
        }

        // ---- Win+D keyboard-hook safety net ---------------------------------

        private void OnWinKeyD()
        {
            // Called from the low-level keyboard hook: only queue work.
            _window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Handle == IntPtr.Zero || _window.Topmost || !_window.IsVisible) return;
                if (_attached)
                {
                    GadgetLog.Write("OnWinKeyD: hosted in desktop layer -> unaffected");
                    return;
                }

                GadgetLog.Write("OnWinKeyD: not hosted -> retry hosting, then check desktop state");
                DoAttach();
                if (_attached) return;

                // Give explorer a moment to finish "Show desktop", then make
                // sure we are visible (non-blocking one-shot timer).
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    RestoreIfMinimized();
                    UpdateDesktopState(GetForegroundWindow());
                };
                timer.Start();
            }));
        }

        // ---- hosting --------------------------------------------------------

        /// <summary>
        /// After a failed attach, retry once per second up to <paramref name="maxRetries"/>
        /// times (explorer may still be starting), then stop.
        /// </summary>
        private void RetryAttachLater(int maxRetries = 5)
        {
            if (_attached || _retryTimer != null) return;
            int done = 0;
            _retryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _retryTimer.Tick += (_, _) =>
            {
                done++;
                if (!_attached && !_window.Topmost) DoAttach();
                if (_attached || _window.Topmost || done >= maxRetries)
                {
                    _retryTimer?.Stop();
                    _retryTimer = null;
                }
            };
            _retryTimer.Start();
        }

        /// <summary>
        /// Re-parents the window into the desktop host WorkerW if one exists,
        /// otherwise applies the fallback Z-order placement. Safe to call
        /// repeatedly; never blocks.
        /// </summary>
        public void DoAttach()
        {
            IntPtr handle = Handle;
            // Not while hidden by the user (tray toggle): attaching would show it.
            if (handle == IntPtr.Zero || _attached || _window.Topmost || _inProgress || !_window.IsVisible) return;

            _inProgress = true;
            try
            {
                // Remember current SCREEN position before changing parents.
                if (GetWindowRect(handle, out RECT r) && r.Right > r.Left)
                {
                    _screenLeft = r.Left;
                    _screenTop = r.Top;
                }

                IntPtr workerw = FindHostWorkerW();
                if (workerw == IntPtr.Zero)
                {
                    _attachFailures++;
                    if (_attachFailures == 1)
                        GadgetLog.Write("DoAttach: no visible DefView-owning WorkerW -> fallback (bottom Z-order + desktop-state tracking)");

                    if (!_desktopRaised) PinAboveDesktop(handle);
                    UpdateDesktopState(GetForegroundWindow());
                    return;
                }
                _attachFailures = 0;

                // Leave the fallback "raised" state before re-parenting.
                if (_desktopRaised)
                {
                    _desktopRaised = false;
                    SetWindowPos(handle, HWND_NOTOPMOST, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }

                // Convert screen coords to the WorkerW's client coords.
                var pt = new POINT { X = (int)_screenLeft, Y = (int)_screenTop };
                ScreenToClient(workerw, ref pt);

                if (SetParent(handle, workerw) == IntPtr.Zero && GetParent(handle) != workerw)
                {
                    GadgetLog.Write($"DoAttach: SetParent failed (error {Marshal.GetLastWin32Error()}) -> fallback");
                    PinAboveDesktop(handle);
                    return;
                }

                long style = GetWindowLongPtr(handle, GWL_STYLE);
                SetWindowLongPtr(handle, GWL_STYLE, (style & ~WS_POPUP) | WS_CHILD);

                SetWindowPos(handle, IntPtr.Zero, pt.X, pt.Y, 0, 0,
                    SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED |
                    SWP_SHOWWINDOW | SWP_NOACTIVATE);

                ShowWindow(handle, SW_SHOWNA);

                _attached = true;
                _workerw = workerw;
                GadgetLog.Write($"DoAttach: hosted in WorkerW 0x{workerw.ToInt64():X} at client ({pt.X},{pt.Y}) visible={IsWindowVisible(handle)} iconic={IsIconic(handle)}");
            }
            catch (Exception ex)
            {
                GadgetLog.Write($"DoAttach: error {ex.Message}");
            }
            finally
            {
                _inProgress = false;
            }
        }

        /// <summary>
        /// Returns the window to a normal top-level window (WS_POPUP) at the
        /// same screen position. Used when "Always on top" is turned on, when
        /// the host becomes unusable, and before close/dispose.
        /// </summary>
        public void RestoreToDesktopLayer()
        {
            IntPtr handle = Handle;
            if (handle == IntPtr.Zero || _inProgress) return;

            _desktopRaised = false; // WPF's Topmost / the caller now own the Z-order
            if (!_attached && GetParent(handle) == IntPtr.Zero) return;

            _inProgress = true;
            try
            {
                Detach(handle);
                GadgetLog.Write($"RestoreToDesktopLayer: back to top-level at ({_screenLeft},{_screenTop})");
            }
            catch (Exception ex)
            {
                GadgetLog.Write($"RestoreToDesktopLayer: error {ex.Message}");
            }
            finally
            {
                _inProgress = false;
            }
        }

        private void Detach(IntPtr handle)
        {
            // Capture absolute position before reparenting.
            if (GetWindowRect(handle, out RECT r) && r.Right > r.Left)
            {
                _screenLeft = r.Left;
                _screenTop = r.Top;
            }

            SetParent(handle, IntPtr.Zero);
            long style = GetWindowLongPtr(handle, GWL_STYLE);
            SetWindowLongPtr(handle, GWL_STYLE, (style & ~WS_CHILD) | WS_POPUP);

            int exStyle = GetWindowLong(handle, GWL_EXSTYLE);
            SetWindowLong(handle, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

            SetWindowPos(handle, IntPtr.Zero, (int)_screenLeft, (int)_screenTop, 0, 0,
                SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOACTIVATE);

            _attached = false;
            _workerw = IntPtr.Zero;
        }

        /// <summary>
        /// Returns a VISIBLE top-level WorkerW that owns SHELLDLL_DefView, or
        /// IntPtr.Zero. Hidden WorkerWs are skipped so a host that "Show desktop"
        /// or explorer has hidden is never selected again. Progman is never
        /// returned (see class summary).
        /// </summary>
        private static IntPtr FindHostWorkerW()
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                if (ClassNameOf(hWnd) == "WorkerW" && IsWindowVisible(hWnd) &&
                    FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>
        /// Returns the top-level window that currently shows the desktop icons
        /// (the WorkerW or Progman owning SHELLDLL_DefView), or Progman.
        /// </summary>
        private static IntPtr FindDesktopIconWindow()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero &&
                FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                return progman;

            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                if (ClassNameOf(hWnd) == "WorkerW" &&
                    FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    found = hWnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found != IntPtr.Zero ? found : progman;
        }

        /// <summary>
        /// Fallback placement: put the gadget directly above the desktop icon
        /// window, i.e. below all normal application windows but never behind
        /// the desktop itself.
        /// </summary>
        private static void PinAboveDesktop(IntPtr handle)
        {
            const uint flags = SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE;
            IntPtr desktop = FindDesktopIconWindow();
            if (desktop == IntPtr.Zero)
            {
                SetWindowPos(handle, HWND_BOTTOM, 0, 0, 0, 0, flags);
                return;
            }

            IntPtr above = GetWindow(desktop, GW_HWNDPREV);
            if (above == handle) return; // already directly above the desktop
            if (above == IntPtr.Zero)
            {
                // Desktop is the top-most normal window: just sit at the top of
                // the non-topmost band (nothing else to stay below).
                SetWindowPos(handle, HWND_NOTOPMOST, 0, 0, 0, 0, flags);
                return;
            }
            // Insert after the window right above the desktop => between it
            // and the desktop.
            SetWindowPos(handle, above, 0, 0, 0, 0, flags);
        }

        private static string ClassNameOf(IntPtr hWnd)
        {
            var sb = new StringBuilder(64);
            GetClassName(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        // 64-bit-safe Get/SetWindowLong wrappers.
        private static long GetWindowLongPtr(IntPtr hWnd, int nIndex)
            => IntPtr.Size == 8
                ? GetWindowLongPtr64(hWnd, nIndex).ToInt64()
                : GetWindowLong(hWnd, nIndex);

        private static void SetWindowLongPtr(IntPtr hWnd, int nIndex, long value)
        {
            if (IntPtr.Size == 8)
                SetWindowLongPtr64(hWnd, nIndex, new IntPtr(value));
            else
                SetWindowLong(hWnd, nIndex, unchecked((int)value));
        }

        // ---- message handling ----------------------------------------------

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                // Explorer (re)started: the desktop window tree is new.
                GadgetLog.Write("TaskbarCreated: explorer restarted -> re-evaluating desktop hosting");
                _window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_window.Topmost) return;
                    if (_attached && (!IsWindow(_workerw) || GetParent(hwnd) != _workerw))
                        RestoreToDesktopLayer();
                    DoAttach();
                    if (!_attached) RetryAttachLater();
                }));
            }
            else if (msg == WM_WINDOWPOSCHANGED && _attached && !_inProgress)
            {
                // Host sanity check, at most once per second, only while hosted.
                DateTime now = DateTime.UtcNow;
                if ((now - _lastSanityCheck).TotalSeconds >= 1)
                {
                    _lastSanityCheck = now;
                    IntPtr parent = GetParent(hwnd);
                    bool hostGone = parent != _workerw || !IsWindow(_workerw);
                    bool hostHidden = !hostGone && !IsWindowVisible(_workerw);
                    if (hostGone || hostHidden)
                    {
                        GadgetLog.Write($"WndProc: host {(hostGone ? "lost" : "hidden")} (parent=0x{parent.ToInt64():X}) -> detach and re-host");
                        // Deferred: never re-parent from inside WM_WINDOWPOSCHANGED.
                        _window.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            RestoreToDesktopLayer();
                            // FindHostWorkerW skips hidden WorkerWs, so this either
                            // finds a different, visible host or uses the fallback
                            // — it can never loop on the same hidden host.
                            DoAttach();
                        }));
                    }
                }
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            GadgetLog.WinKeyDPressed -= OnWinKeyD;
            _retryTimer?.Stop();
            _retryTimer = null;
            if (_foregroundHook != IntPtr.Zero) { UnhookWinEvent(_foregroundHook); _foregroundHook = IntPtr.Zero; }
            if (_minimizeHook != IntPtr.Zero) { UnhookWinEvent(_minimizeHook); _minimizeHook = IntPtr.Zero; }
            _source?.RemoveHook(WndProc);
            _source = null;
            if (_attached)
            {
                try { RestoreToDesktopLayer(); } catch { /* closing anyway */ }
            }
        }
    }
}
