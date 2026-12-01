using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ConnectivityGadget.Services
{
    /// <summary>
    /// Makes a WPF window behave like a real desktop gadget using the classic
    /// "Vista Sidebar gadgets / Rainmeter desktop" technique:
    ///
    ///   1. Locate the WorkerW window that owns SHELLDLL_DefView (the desktop
    ///      icon layer maintained by explorer on Windows 10 and some Win11
    ///      states).
    ///   2. Re-parent our window INTO that WorkerW with SetParent().
    ///
    /// Once hosted inside the desktop's own window tree, Win+D ("Show desktop")
    /// cannot minimize or hide the gadget at all — explorer only minimizes
    /// top-level application windows, never children of the desktop layer. This
    /// is why classic sidebar gadgets survived Win+D while ordinary windows did
    /// not.
    ///
    /// IMPORTANT (v1.4.4): we NEVER parent into Progman itself — "Show desktop"
    /// toggles Progman's visibility, which would hide any child parented into
    /// it (this caused the invisible-gadget regression in v1.4.1-1.4.3). When
    /// no DefView-owning WorkerW exists (default Win11 layout), hosting is
    /// skipped and we fall back to bottom-Z pinning plus the Win+D self-restore
    /// safety net.
    ///
    /// Previous versions tried to DETECT and UNDO the minimize after the fact
    /// (SC_MINIMIZE interception, SW_RESTORE dances, Z-order re-pinning). Those
    /// approaches proved unreliable on recent Windows builds; hosting is the
    /// primary mechanism wherever the OS supports it.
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
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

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

        // ---- state ----------------------------------------------------------
        private readonly Window _window;
        private HwndSource? _source;
        private IntPtr _workerw = IntPtr.Zero;
        private volatile bool _attached;   // currently parented into WorkerW
        private bool _inProgress;          // re-entrancy guard
        private int _attachFailures;       // consecutive failures -> stop retry storm

        // Remembered screen position so attach/detach round-trips keep the
        // gadget exactly where the user dragged it.
        private double _screenLeft, _screenTop;

        public GadgetWindowHelper(Window window)
        {
            _window = window;
        }

        /// <summary>True when the gadget is hosted in the desktop layer (Win+D-proof).</summary>
        public bool IsAttached => _attached;

        /// <summary>Call from the window's OnSourceInitialized.</summary>
        public void Attach()
        {
            IntPtr handle = new WindowInteropHelper(_window).Handle;
            if (handle == IntPtr.Zero) return;

            // Tool window + no-activate: keeps the gadget out of Alt+Tab and
            // prevents it from stealing focus — standard widget behavior.
            int exStyle = GetWindowLong(handle, GWL_EXSTYLE);
            SetWindowLong(handle, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

            _screenLeft = _window.Left;
            _screenTop = _window.Top;

            _source = HwndSource.FromHwnd(handle);
            _source?.AddHook(WndProc);

            // If we are ever shown again while not attached (e.g. after explorer
            // restarted and destroyed our host), try to attach once more.
            _window.IsVisibleChanged += (_, e) =>
            {
                if ((bool)e.NewValue && !_attached && !_window.Topmost)
                    DoAttach();
            };

            // Win+D detection via the global low-level keyboard hook. This is a
            // safety net for systems where hosting fails or explorer recreates
            // the desktop tree: if the gadget gets minimized anyway, restore
            // ONLY ourselves (never touch other apps' minimize state).
            GadgetLog.WinKeyDPressed += OnWinKeyD;

            // Defer the first attach until layout/DWM have settled; doing it
            // synchronously inside OnSourceInitialized sometimes lands before
            // the window is fully realized and SetParent misbehaves.
            _window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() =>
                {
                    if (!_window.Topmost) DoAttach();
                    if (!_attached) RetryAttachLater();
                }));
        }

        /// <summary>
        /// Safety-net handler for Win+D: if hosting worked, nothing happens
        /// (the gadget is a child of the desktop and cannot be minimized).
        /// If hosting failed and the window got minimized anyway, un-minimize
        /// just this window and retry attaching.
        /// </summary>
        private void OnWinKeyD()
        {
            try
            {
                _window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    IntPtr hwnd = new WindowInteropHelper(_window).Handle;
                    if (hwnd == IntPtr.Zero) return;

                    if (_attached)
                    {
                        // Hosted: Win+D cannot affect us. Log only if something
                        // unexpected happened (e.g. iconic despite hosting).
                        if (IsIconic(hwnd))
                            GadgetLog.Write("OnWinKeyD: attached but iconic?! restoring");
                        else
                            GadgetLog.Write("OnWinKeyD: attached -> unaffected");
                        return;
                    }

                    bool iconic = IsIconic(hwnd);
                    bool visible = IsWindowVisible(hwnd);
                    GadgetLog.Write($"OnWinKeyD: NOT attached (iconic={iconic} visible={visible}) -> self-restore + retry");

                    if (iconic || !visible)
                    {
                        ShowWindow(hwnd, 9 /* SW_RESTORE */);
                        if (_window.WindowState == WindowState.Minimized)
                            _window.WindowState = WindowState.Normal;
                    }
                    DoAttach();
                    if (!_attached) RetryAttachLater();
                }));
            }
            catch (Exception ex)
            {
                GadgetLog.Write("OnWinKeyD error: " + ex.Message);
            }
        }

        /// <summary>
        /// After a failed attach, retry a few times with delay (explorer may
        /// need a moment to spawn the WorkerW), then give up gracefully so we
        /// don't spam logs/CPU. The fallback bottom-Z pin is applied meanwhile.
        /// </summary>
        private void RetryAttachLater(int maxRetries = 5)
        {
            if (_attached) return;
            int done = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (_attached || ++done > maxRetries) return;
                DoAttach();
                if (_attached || done == maxRetries) return;
                timer.Start();
            };
            timer.Start();
        }

        /// <summary>
        /// Spawns the wallpaper WorkerW (if needed) and re-parents our window
        /// into it. Safe to call repeatedly; no-op if already attached.
        /// </summary>
        public void DoAttach()
        {
            IntPtr handle = new WindowInteropHelper(_window).Handle;
            if (handle == IntPtr.Zero || _attached || _window.Topmost || _inProgress) return;

            _inProgress = true;
            try
            {
                // Remember current SCREEN position before changing parents.
                if (GetWindowRect(handle, out RECT r) && r.Right > r.Left)
                {
                    _screenLeft = r.Left;
                    _screenTop = r.Top;
                }

                IntPtr workerw = GetOrCreateWorkerW();
                if (workerw == IntPtr.Zero)
                {
                    _attachFailures++;
                    GadgetLog.Write($"DoAttach: no DefView-owning WorkerW exists on this system (failure #{_attachFailures}) -> fallback bottom-Z pin + self-restore safety net");
                    PinBottomAboveProgman(handle);
                    ShowWindow(handle, 5 /* SW_SHOW */);
                    if (!_window.IsVisible)
                        _window.Dispatcher.BeginInvoke(new Action(() => _window.Show()));
                    return;
                }
                _attachFailures = 0;

                // Convert screen coords to the WorkerW's client coords.
                var pt = new POINT { X = (int)_screenLeft, Y = (int)_screenTop };
                ScreenToClient(workerw, ref pt);

                // v1.4.4 fix for the "invisible gadget" regression:
                //
                // The previous attempt added WS_EX_APPWINDOW before re-parenting,
                // but the log proved the real problem was different: the
                // WM_SPAWN_WORKERW message does NOT exist on modern Windows
                // builds (Win11 24H2 / 25H2), so no new wallpaper WorkerW is
                // ever created. FindHostWorkerW() then returned Progman itself
                // as the host — and parenting into Progman hides the child
                // because Progman's own visibility is toggled by "Show desktop".
                // Result: IsWindowVisible()==false and nothing renders.
                //
                // Correct approach: only host inside an EXISTING WorkerW that
                // owns SHELLDLL_DefView (the classic Sidebar-gadget technique).
                // On Win+D explorer recreates the desktop tree and our hosted
                // window survives; the sanity check in WndProc re-attaches if
                // the host is destroyed. If no such WorkerW exists we do NOT
                // parent anywhere (never Progman!) and fall back to bottom-Z
                // pinning instead.
                //
                // Also: keep WS_EX_TOOLWINDOW|NOACTIVATE while hosted (widget
                // behavior) — rendering as a child does not require any ex-style
                // changes. Remove WS_EX_APPWINDOW tweaks entirely.
                SetParent(handle, workerw);           // returns NULL on failure

                long style = GetWindowLongPtr(handle, GWL_STYLE);
                SetWindowLongPtr(handle, GWL_STYLE, (style & ~WS_POPUP) | WS_CHILD);

                SetWindowPos(handle, IntPtr.Zero, pt.X, pt.Y, 0, 0,
                    SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED |
                    SWP_SHOWWINDOW | SWP_NOACTIVATE);

                ShowWindow(handle, 5 /* SW_SHOW */);
                if (!_window.IsVisible)
                    _window.Dispatcher.BeginInvoke(new Action(() => _window.Show()));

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
        /// Returns our window to the normal top-level desktop layer (WS_POPUP).
        /// Used when switching to "Always on top" mode and before close/dispose.
        /// </summary>
        public void RestoreToDesktopLayer()
        {
            IntPtr handle = new WindowInteropHelper(_window).Handle;
            if (handle == IntPtr.Zero || (!_attached && GetParent(handle) == IntPtr.Zero)) return;
            if (_inProgress) return;

            _inProgress = true;
            try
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

                // Undo the hosted-mode tweaks: re-apply WS_EX_TOOLWINDOW so the
                // gadget stays out of Alt+Tab as a top-level window again.
                int exStyle = GetWindowLong(handle, GWL_EXSTYLE);
                SetWindowLong(handle, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);

                SetWindowPos(handle, IntPtr.Zero, (int)_screenLeft, (int)_screenTop, 0, 0,
                    SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOACTIVATE);

                _attached = false;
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

        /// <summary>
        /// Finds a WorkerW window that owns a SHELLDLL_DefView child — the
        /// desktop layer. On Windows 10 (and some Windows 11 states) explorer
        /// keeps the icons in such a WorkerW instead of directly inside
        /// Progman; hosting our gadget there is the classic Sidebar-gadget
        /// technique and survives Win+D.
        ///
        /// IMPORTANT (v1.4.4): we must NEVER host inside Progman itself.
        /// "Show desktop" hides/toggles Progman, so any child parented into it
        /// disappears with it (this caused the invisible-gadget regression).
        /// If no DefView-owning WorkerW exists, hosting is not possible on this
        /// system state and we fall back to bottom-Z pinning.
        /// </summary>
        private static IntPtr GetOrCreateWorkerW()
        {
            // The previously-used WM_SPAWN_WORKERW (0x052C) trick does not
            // exist on modern Windows builds; sending it is a harmless no-op
            // but relying on it produced no host window, so we now simply look
            // for the WorkerW explorer already maintains.
            for (int attempt = 0; attempt < 10; attempt++)
            {
                IntPtr candidate = FindHostWorkerW();
                if (candidate != IntPtr.Zero) return candidate;
                System.Threading.Thread.Sleep(50);
            }
            return IntPtr.Zero;
        }

        /// <summary>
        /// Returns the WorkerW that owns SHELLDLL_DefView (the icon/desktop
        /// layer), or IntPtr.Zero when the desktop lives directly in Progman
        /// (default Windows 11 layout) — in which case hosting is skipped.
        /// </summary>
        private static IntPtr FindHostWorkerW()
        {
            // Preferred path: the WorkerW right after Progman in Z-order that
            // owns the SHELLDLL_DefView child (classic enumeration used by
            // Sidebar gadgets / Rainmeter's desktop mode).
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                IntPtr next = progman;
                int guard = 0;
                while (guard++ < 16)
                {
                    next = GetWindow(next, GW_HWNDNEXT);
                    if (next == IntPtr.Zero) break;
                    if (ClassNameOf(next) == "WorkerW" &&
                        FindWindowEx(next, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                        return next;
                }
            }

            // Fallback: enumerate all top-level windows for a WorkerW that has
            // a SHELLDLL_DefView child.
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

            // NOTE: deliberately NO Progman fallback — see summary above.
            return found;
        }

        private static string ClassNameOf(IntPtr hWnd)
        {
            var sb = new StringBuilder(64);
            GetClassName(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        private const uint GW_HWNDNEXT = 2;

        /// <summary>
        /// Fallback if no WorkerW could be created: place the window at the very
        /// bottom of the Z-order, just above Progman. Less robust than hosting
        /// (explorer may still minimize us), but better than nothing.
        /// </summary>
        private static void PinBottomAboveProgman(IntPtr handle)
        {
            SetWindowPos(handle, new IntPtr(1), 0, 0, 0, 0, // HWND_BOTTOM
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                SetWindowPos(handle, progman, 0, 0, 0, 0,
                    SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            }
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

        private DateTime _lastSanityCheck = DateTime.MinValue;

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_WINDOWPOSCHANGED = 0x0047;

            if (msg == WM_WINDOWPOSCHANGED)
            {
                // Periodic sanity check (max once per second): explorer may
                // recreate/destroy the desktop tree (Win+D on Win10, theme or
                // resolution changes, explorer restart). If our host WorkerW is
                // gone — or still exists but no longer shows its DefView, which
                // means "Show desktop" hid it and therefore hides us too —
                // detach and re-attach into a fresh host.
                DateTime now = DateTime.Now;
                if ((now - _lastSanityCheck).TotalSeconds >= 1)
                {
                    _lastSanityCheck = now;
                    IntPtr parent = GetParent(hwnd);

                    if (_attached)
                    {
                        bool hostGone = parent != _workerw || !IsWindowVisible(_workerw);
                        if (hostGone)
                        {
                            GadgetLog.Write($"WndProc: host lost/stale (parent=0x{parent.ToInt64():X}) -> re-attaching");
                            _attached = false;
                            // Our window may still be parented to a hidden host;
                            // un-parent first so DoAttach starts from top-level.
                            SetParent(hwnd, IntPtr.Zero);
                            long st = GetWindowLongPtr(hwnd, GWL_STYLE);
                            SetWindowLongPtr(hwnd, GWL_STYLE, (st & ~WS_CHILD) | WS_POPUP);
                            DoAttach();
                            if (!_attached) RetryAttachLater();
                        }
                    }
                    else if (!_window.Topmost && !_inProgress && parent == IntPtr.Zero &&
                             (_window.IsVisible || _window.WindowState == WindowState.Minimized))
                    {
                        // Not hosted (previous attach failed, e.g. Win11 layout
                        // without a DefView WorkerW) and not in Topmost mode:
                        // keep trying quietly at most once per second. This also
                        // covers explorer switching layouts after a wallpaper
                        // change, which makes hosting possible later on.
                        DoAttach();
                    }
                }
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            _source?.RemoveHook(WndProc);
            _source = null;
            if (_attached)
            {
                try { RestoreToDesktopLayer(); } catch { /* closing anyway */ }
            }
        }
    }
}
