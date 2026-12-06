using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace ConnectivityGadget.Services
{
    /// <summary>
    /// Lightweight diagnostics log used to figure out exactly what Windows does
    /// to the gadget window when Win+D ("Show desktop") is pressed.
    /// Every line carries a timestamp and enough native state (window styles,
    /// visibility, minimized flag, Z-order position) to identify the mechanism
    /// that hides the window.
    /// Log file: %LOCALAPPDATA%\ConnectivityGadget\logs\gadget.log
    ///
    /// Logging is off unless <see cref="Enabled"/> is set (Settings → Options →
    /// "Write diagnostics log", default off). While it is off nothing is
    /// written and no file is created; the keyboard hook still runs because
    /// the Win+D handling needs it.
    /// </summary>
    public static class GadgetLog
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int WS_VISIBLE = 0x10000000;
        private const int WS_MINIMIZE = 0x20000000;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private static readonly object _sync = new();
        private static StreamWriter? _writer;
        private static string _path = "";

        private static bool _enabled;
        private static bool _startedThisRun;

        /// <summary>Full path of the log file (also when logging is off).</summary>
        public static string LogPath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ConnectivityGadget", "logs", "gadget.log");

        /// <summary>
        /// Turns logging on or off. Turning it on opens the log file: the first
        /// time in a run it starts a fresh file, later (re-enabled in the same
        /// run) it appends. Turning it off writes a last line and closes the file.
        /// </summary>
        public static bool Enabled
        {
            get { lock (_sync) return _enabled; }
            set
            {
                lock (_sync)
                {
                    if (_enabled == value) return;
                    if (value)
                    {
                        _enabled = true;
                        Init();
                    }
                    else
                    {
                        Write("=== diagnostics log turned off ===");
                        _enabled = false;
                        try { _writer?.Dispose(); } catch { }
                        _writer = null;
                    }
                }
            }
        }

        /// <summary>Opens the log file if logging is enabled (no-op otherwise).</summary>
        public static void Init()
        {
            lock (_sync)
            {
                if (!_enabled || _writer != null) return;
                try
                {
                    _path = LogPath;
                    Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                    // Fresh file per run so diagnosis logs stay small and readable;
                    // re-enabling in the same run appends.
                    bool append = _startedThisRun;
                    _startedThisRun = true;
                    _writer = new StreamWriter(_path, append) { AutoFlush = true };
                    Write(append
                        ? "=== diagnostics log turned on ==="
                        : $"=== session start === version={AppVersionString()} OS={Environment.OSVersion} " +
                          $"64bit={Environment.Is64BitOperatingSystem} localPath={_path}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("GadgetLog.Init failed: " + ex);
                }
            }
        }

        private static string AppVersionString()
        {
            try
            {
                var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                return v?.ToString(3) ?? "?";
            }
            catch { return "?"; }
        }

        public static void Write(string message)
        {
            lock (_sync)
            {
                if (!_enabled) return;
                if (_writer == null) Init();
                try { _writer?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{System.Threading.Thread.CurrentThread.ManagedThreadId:D2}] {message}"); }
                catch (Exception ex) { Debug.WriteLine("GadgetLog write failed: " + ex); }
            }
        }

        /// <summary>Dumps the full native state of a window (styles, visibility, Z-order).</summary>
        public static void DumpWindow(string tag, Window window)
        {
            if (!Enabled) return;
            try
            {
                IntPtr h = new WindowInteropHelper(window).Handle;
                if (h == IntPtr.Zero) { Write($"{tag}: handle not created yet"); return; }

                int style = GetWindowLong(h, GWL_STYLE);
                int exStyle = GetWindowLong(h, GWL_EXSTYLE);
                bool visible = IsWindowVisible(h);
                bool iconic = IsIconic(h);
                GetWindowRect(h, out RECT r);

                int zPos = ZOrderPosition(h, out IntPtr above);

                Write($"{tag}: hwnd=0x{h:X} wpfVisible={window.IsVisible} wpfState={window.WindowState} " +
                      $"topmost={window.Topmost} | native visible={visible} iconic={iconic} " +
                      $"style=0x{style:X8}{Flag(style, WS_VISIBLE, "WS_VISIBLE")}{Flag(style, WS_MINIMIZE, "WS_MINIMIZE")} " +
                      $"ex=0x{exStyle:X8}{Flag(exStyle, WS_EX_TOPMOST, "TOPMOST")}{Flag(exStyle, WS_EX_TOOLWINDOW, "TOOLWIN")}" +
                      $"{Flag(exStyle, WS_EX_NOACTIVATE, "NOACTIVATE")} " +
                      $"rect=({r.Left},{r.Top},{r.Right},{r.Bottom}) zPosFromTop={zPos} above={(above == IntPtr.Zero ? "HWND_TOP" : "0x" + above.ToString("X"))}");
            }
            catch (Exception ex)
            {
                Write($"{tag}: dump failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Walks the Z-order from the top down and returns how many windows sit
        /// above this one (-1 if enumeration failed). Also reports which window
        /// sits directly below it (the current insert-after anchor).
        /// </summary>
        private static int ZOrderPosition(IntPtr hwnd, out IntPtr below)
        {
            below = IntPtr.Zero;
            try
            {
                // Enumerate top->bottom via GetWindow(GW_HWNDPREV) starting at the top.
                IntPtr cur = GetAncestorTop(hwnd);
                int pos = 0;
                IntPtr prev = IntPtr.Zero;
                while (cur != IntPtr.Zero && cur != hwnd && pos < 2000)
                {
                    prev = cur;
                    cur = GetWindow(cur, GW_HWNDNEXT);
                    pos++;
                }
                below = prev;
                return cur == hwnd ? pos : -1;
            }
            catch { return -1; }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        private const uint GW_HWNDNEXT = 2;

        private static IntPtr GetAncestorTop(IntPtr hwnd)
        {
            // Start from the very top of the Z-order: walk back with GW_HWNDPREV until none left.
            IntPtr cur = hwnd;
            int guard = 0;
            while (guard++ < 2000)
            {
                IntPtr prev = GetWindow(cur, 3 /*GW_HWNDPREV*/);
                if (prev == IntPtr.Zero) break;
                cur = prev;
            }
            return cur;
        }

        private static string Flag(int value, int mask, string name) =>
            (value & mask) != 0 ? "|" + name : "";

        /// <summary>
        /// Installs a global keyboard hook (WH_KEYBOARD_LL) that logs every
        /// key press, so we can confirm the exact moment Win+D reaches the
        /// system and correlate it with the window-state dumps.
        /// </summary>
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string? name);
        private delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private static LowLevelProc? _keyProc; // keep alive, prevent GC of delegate
        private static IntPtr _keyHook = IntPtr.Zero;
        private static volatile bool _winDown;
        private static DateTime _lastWinComboLogged = DateTime.MinValue;

        /// <summary>
        /// Raised synchronously from the low-level keyboard hook (on the thread
        /// that installed it) when Win+D is detected. Handlers must not block:
        /// they should only queue work via the Dispatcher. GadgetWindowHelper
        /// subscribes to this so it can undo "Show desktop" for the gadget
        /// when desktop hosting is not active.
        /// </summary>
        public static event Action? WinKeyDPressed;

        public static void StartKeyLogging()
        {
            if (_keyHook != IntPtr.Zero) return;
            try
            {
                _keyProc = HookCallback;
                _keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc,
                    GetModuleHandle(null), 0);
                Write($"key logger installed (handle=0x{_keyHook.ToString("X")})");
            }
            catch (Exception ex)
            {
                Write($"key logger FAILED: {ex.Message}");
            }
        }

        public static void StopKeyLogging()
        {
            if (_keyHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyHook);
                _keyHook = IntPtr.Zero;
                Write("key logger removed");
            }
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    int msg = wParam.ToInt32();
                    if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                    {
                        if (info.vkCode == 0x5B || info.vkCode == 0x5C) // LWin / RWin
                            _winDown = true;
                        else if (info.vkCode == 0x44 && _winDown) // 'D' while Win held => Win+D
                        {
                            // Throttle double-logging (key repeat).
                            if ((DateTime.Now - _lastWinComboLogged).TotalSeconds > 0.5)
                            {
                                _lastWinComboLogged = DateTime.Now;
                                Write(">>> Win+D detected by low-level keyboard hook <<<");
                                // Delegate.BeginInvoke is not supported on .NET 8
                                // (PlatformNotSupportedException), so invoke the
                                // handler directly. Handlers must only queue work
                                // (Dispatcher.BeginInvoke) and return immediately
                                // so the hook chain is never blocked.
                                var handler = WinKeyDPressed;
                                if (handler != null)
                                {
                                    try { handler(); }
                                    catch (Exception ex) { Write("WinKeyDPressed handler error: " + ex.Message); }
                                }
                            }
                        }
                    }
                    if (msg == 0x0101 || msg == 0x0105) // KEYUP / SYSKEYUP
                    {
                        if (info.vkCode == 0x5B || info.vkCode == 0x5C)
                            _winDown = false;
                    }
                }
            }
            catch { /* never throw from a hook */ }
            return CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }
    }
}
