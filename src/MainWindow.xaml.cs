using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Hardcodet.Wpf.TaskbarNotification;
using ConnectivityGadget.Models;
using ConnectivityGadget.Services;

namespace ConnectivityGadget
{
    public partial class MainWindow : Window
    {
        public ObservableCollection<PingTargetViewModel> Targets { get; } = new();
        private readonly PingService _pingService;
        private readonly SettingsService _settingsService;
        private TaskbarIcon? _trayIcon;
        private GadgetWindowHelper? _gadgetHelper;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = this;
            _settingsService = new SettingsService();
            _pingService = new PingService();

            LoadSettings();
            // A deleted target has no summary any more.
            Targets.CollectionChanged += (_, _) =>
            {
                if (_summaryWindow != null && !Targets.Contains(_summaryWindow.Target))
                    _summaryWindow.Close();
            };
            InitTrayIcon();
            StartPingLoop();
        }

        /// <summary>Application version, read from the assembly (set via &lt;Version&gt; in the .csproj).</summary>
        private static string AppVersion => AppInfo.Version;

        private AboutWindow? _aboutWindow;

        /// <summary>
        /// Shows the About window (tray "About" item or the Settings window's
        /// About button). If it is already open it is brought to the front
        /// instead of opening a second one.
        /// </summary>
        public void ShowAbout(Window? owner = null)
        {
            if (_aboutWindow != null)
            {
                _aboutWindow.Activate();
                return;
            }

            _aboutWindow = new AboutWindow();
            // Owner: the caller, else an open Settings window, else the gadget.
            Window ownerWindow = owner ?? (Window?)_settingsWindow ?? this;
            if (ownerWindow.IsVisible)
                _aboutWindow.Owner = ownerWindow;
            else
                _aboutWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try
            {
                _aboutWindow.ShowDialog();
            }
            finally
            {
                _aboutWindow = null;
            }
        }

        private void InitTrayIcon()
        {
            var menu = new ContextMenu();

            // About: version, build time and repository address.
            var aboutItem = new MenuItem { Header = "About" };
            aboutItem.Click += (s, e) => ShowAbout();
            menu.Items.Add(aboutItem);

            menu.Items.Add(new Separator());

            var settingsItem = new MenuItem { Header = "Settings" };
            settingsItem.Click += (s, e) => OpenSettingsFromTray();
            menu.Items.Add(settingsItem);

            menu.Items.Add(new Separator());

            var exitItem = new MenuItem { Header = "Exit" };
            exitItem.Click += (s, e) => ExitApplication();
            menu.Items.Add(exitItem);

            _trayIcon = new TaskbarIcon
            {
                Icon = CreateTrayIcon(),
                ToolTipText = $"Connectivity Gadget v{AppVersion}",
                ContextMenu = menu
            };
            _trayIcon.TrayMouseDoubleClick += (s, e) => OpenSettingsFromTray();
        }

        /// <summary>Draws a simple green signal icon at runtime (no asset needed).</summary>
        private static Icon CreateTrayIcon()
        {
            using var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var brush = new SolidBrush(Color.FromArgb(60, 220, 100));
                g.FillEllipse(brush, 2, 2, 12, 12);
                using var pen = new Pen(Color.White, 1.5f);
                g.DrawArc(pen, 3, 3, 10, 10, 200, 140);
            }
            IntPtr hIcon = bmp.GetHicon();
            try
            {
                // Fully qualify with System.Drawing to avoid clashing with
                // the inherited static Window.Icon property (CS0120).
                using var tmp = System.Drawing.Icon.FromHandle(hIcon);
                return (System.Drawing.Icon)tmp.Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        /// <summary>Opens the Settings window from the tray (double-click or the
        /// "Settings" menu item).</summary>
        public void OpenSettingsFromTray()
        {
            if (!IsVisible) Show();
            OpenSettings();
        }

        private void ExitApplication()
        {
            GadgetLog.Write("Exit: tray menu Exit clicked");
            SavePosition();
            GadgetLog.StopKeyLogging();
            _trayIcon?.Dispose();
            _trayIcon = null;
            // Explicit quit from the tray menu — shuts the app down for real.
            ((App)Application.Current).ExitFromTray();
        }

        /// <summary>Opens the diagnostics log with the default app (the Settings
        /// window's "Open log" button).</summary>
        public void OpenDiagnosticsLog(Window? owner = null)
        {
            try
            {
                bool exists = System.IO.File.Exists(GadgetLog.LogPath);
                if (!GadgetLog.Enabled && !exists)
                {
                    ShowLogMessage(owner,
                        "The diagnostics log is turned off.\n\n" +
                        "Turn on \"Write diagnostics log\" in Settings → Options to record it.",
                        MessageBoxImage.Information);
                    return;
                }
                if (!exists)
                {
                    ShowLogMessage(owner, $"No log file yet at:\n{GadgetLog.LogPath}", MessageBoxImage.Information);
                    return;
                }
                // Logging is off but a log from an earlier run exists: open it,
                // it is the most recent one there is.
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = GadgetLog.LogPath,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowLogMessage(owner, "Could not open log: " + ex.Message, MessageBoxImage.Warning);
            }
        }

        /// <summary>Opens settings.json in the default text editor (the
        /// Settings window's "Show settings file" button).</summary>
        public void OpenSettingsFile(Window owner)
        {
            try
            {
                SavePosition(); // the file exists and is up to date
                TextEditorLauncher.Open(_settingsService.FilePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, $"Could not open the settings file:\n{_settingsService.FilePath}\n\n{ex.Message}",
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static void ShowLogMessage(Window? owner, string text, MessageBoxImage icon)
        {
            if (owner != null && owner.IsVisible)
                MessageBox.Show(owner, text, "Diagnostics log", MessageBoxButton.OK, icon);
            else
                MessageBox.Show(text, "Diagnostics log", MessageBoxButton.OK, icon);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            GadgetLog.Init();
            GadgetLog.Write("MainWindow.OnSourceInitialized: window handle created");
            GadgetLog.DumpWindow("before Attach", this);
            // Pin the gadget to the desktop layer so Win+D ("Show desktop")
            // does not hide it (see GadgetWindowHelper).
            _gadgetHelper = new GadgetWindowHelper(this);
            _gadgetHelper.Attach();
            GadgetLog.DumpWindow("after Attach", this);
            // Start logging Win-key combos globally so we can correlate the
            // exact moment Win+D is pressed with window-state changes.
            GadgetLog.StartKeyLogging();
        }

        /// <summary>
        /// Called by the settings window when the "Always on top" option changes.
        /// </summary>
        public void ApplyTopmostSetting(bool enabled)
        {
            GadgetLog.Write($"ApplyTopmostSetting: enabled={enabled}");
            if (enabled)
            {
                // "Always on top" mode: normal topmost window, taken out of the
                // desktop layer. Note: Win+D hides topmost windows by design;
                // disable this option to get back the Win+D-proof gadget behavior.
                _gadgetHelper?.RestoreToDesktopLayer();
                Topmost = true;
            }
            else
            {
                // Gadget mode: not topmost, hosted inside the desktop's WorkerW
                // layer so Win+D "Show desktop" cannot minimize/hide us at all.
                Topmost = false;
                _gadgetHelper?.DoAttach();
            }
            GadgetLog.DumpWindow("after ApplyTopmostSetting", this);
            SavePosition();
        }

        private void LoadSettings()
        {
            var config = _settingsService.Load();
            // First, so that everything after this is logged (or not).
            GadgetLog.Enabled = config.EnableDiagnosticLog;
            Left = config.WindowLeft;
            Top = config.WindowTop;
            Width = config.WindowWidth;

            foreach (var target in config.GetEffectiveTargets())
            {
                var vm = new PingTargetViewModel(target.Address)
                {
                    Alias = target.Alias ?? "",
                    Mode = target.EffectiveMode,
                    IntervalSeconds = target.EffectiveIntervalSeconds,
                    WindowSize = target.WindowSize,
                    TimeoutMs = target.EffectiveTimeoutMs,
                    ClickAction = target.ClickAction ?? "",
                };
                Targets.Add(vm);
            }

            Topmost = config.Topmost;
            ShowIntervalCountdown = config.ShowIntervalCountdown;
        }

        /// <summary>Global option: show a thin line under each target that is
        /// full when a check starts and empties at the end of the interval,
        /// colored like the target's status dot.</summary>
        public bool ShowIntervalCountdown
        {
            get => (bool)GetValue(ShowIntervalCountdownProperty);
            set => SetValue(ShowIntervalCountdownProperty, value);
        }

        public static readonly DependencyProperty ShowIntervalCountdownProperty =
            DependencyProperty.Register(nameof(ShowIntervalCountdown), typeof(bool), typeof(MainWindow),
                new PropertyMetadata(false));

        /// <summary>Global option: write the diagnostics log (default off).</summary>
        public bool DiagnosticLogEnabled => GadgetLog.Enabled;

        /// <summary>Called by the settings window when the diagnostics log option changes.</summary>
        public void ApplyDiagnosticLogSetting(bool enabled)
        {
            GadgetLog.Enabled = enabled;
            if (enabled)
            {
                GadgetLog.Write($"Diagnostics log enabled in Settings (mode: {(_gadgetHelper?.IsAttached == true ? "hosted in WorkerW" : "not hosted / fallback")})");
                GadgetLog.DumpWindow("current state", this);
            }
            SavePosition();
        }

        /// <summary>Called by the settings window when the countdown option changes.</summary>
        public void ApplyIntervalCountdownSetting(bool enabled)
        {
            ShowIntervalCountdown = enabled;
            SavePosition();
        }

        private async void StartPingLoop()
        {
            while (true)
            {
                // Per-target scheduling: each target is only checked once its own
                // interval has elapsed since its last check. The loop ticks at a
                // fine granularity so intervals as low as 1s are honored.
                var now = DateTime.UtcNow;
                var due = Targets.Where(t => !t.IsChecking && t.NextCheckUtc <= now).ToList();
                foreach (var target in due)
                {
                    _ = _pingService.CheckAsync(target);
                }
                await Task.Delay(250);
            }
        }

        // ===== Mouse on the gadget =====
        // Press and drag anywhere: move the gadget.
        // Double-click on a target row: run its click action (if one is
        // defined). Right-click on a target row: show its summary.
        // Targets are edited only in the Settings window.

        private static PingTargetViewModel? TargetFromSource(object source) => source switch
        {
            FrameworkElement fe => fe.DataContext as PingTargetViewModel,
            FrameworkContentElement fce => fce.DataContext as PingTargetViewModel,
            _ => null,
        };

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount >= 2)
            {
                if (TargetFromSource(e.OriginalSource) is { HasClickAction: true } target)
                {
                    e.Handled = true;
                    RunClickAction(target);
                }
                return;
            }

            DragMove(); // returns when the mouse button is released
        }

        private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (TargetFromSource(e.OriginalSource) is { } target)
            {
                e.Handled = true;
                ShowSummary(target);
            }
        }

        private SummaryWindow? _summaryWindow;

        /// <summary>Shows the totals of a target. There is one Summary window;
        /// it switches to the target if it is already open.</summary>
        private void ShowSummary(PingTargetViewModel target)
        {
            if (_summaryWindow == null)
            {
                // No owner: Windows would move the summary to the bottom
                // together with the gadget (desktop-gadget mode).
                _summaryWindow = new SummaryWindow(target)
                {
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Topmost = Topmost,
                };
                _summaryWindow.Closed += (_, _) => _summaryWindow = null;
                _summaryWindow.Show();
            }
            else
            {
                _summaryWindow.ShowTarget(target);
                if (_summaryWindow.WindowState == WindowState.Minimized)
                    _summaryWindow.WindowState = WindowState.Normal;
            }
            _summaryWindow.Activate();
        }

        /// <summary>Runs a target's click action and reports start errors.</summary>
        public void RunClickAction(PingTargetViewModel target)
        {
            try
            {
                ClickActionRunner.Run(target.ClickAction, target.Host, target.Alias);
            }
            catch (Exception ex)
            {
                GadgetLog.Write($"ClickAction failed for {target.Host}: {ex.Message}");
                MessageBox.Show(
                    $"Could not run the click action of \"{target.DisplayName}\":\n\n" +
                    $"{ClickActionRunner.Expand(target.ClickAction, target.Host, target.Alias)}\n\n{ex.Message}",
                    "Connectivity Gadget", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ===== New / Edit target window =====

        private TargetEditWindow? _editWindow;

        /// <summary>Creates the New/Edit dialog with a suitable owner. Returns
        /// null (and brings the open one to the front) if one is already open.</summary>
        private TargetEditWindow? CreateEditWindow(PingTargetViewModel? existing, Window owner)
        {
            if (_editWindow != null)
            {
                _editWindow.Activate();
                return null;
            }

            var dialog = new TargetEditWindow(existing);
            // Not owned by a hidden window or by the gadget while it is hosted
            // inside the desktop window (a child window makes a poor owner).
            bool ownerUsable = owner.IsVisible && !(owner == this && _gadgetHelper?.IsAttached == true);
            if (ownerUsable)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.ShowInTaskbar = true;
            }
            return dialog;
        }

        private bool? ShowEditWindow(TargetEditWindow dialog)
        {
            _editWindow = dialog;
            try
            {
                return dialog.ShowDialog();
            }
            finally
            {
                _editWindow = null;
            }
        }

        /// <summary>Opens the New target window; adds and returns the new
        /// target on OK, null on Cancel.</summary>
        public PingTargetViewModel? NewTarget(Window owner)
        {
            var dialog = CreateEditWindow(null, owner);
            if (dialog == null || ShowEditWindow(dialog) != true) return null;

            var vm = new PingTargetViewModel(dialog.Address)
            {
                Mode = dialog.Mode,
                Alias = dialog.Alias,
                IntervalSeconds = dialog.IntervalSeconds,
                WindowSize = dialog.WindowSize,
                TimeoutMs = dialog.TimeoutMs,
                ClickAction = dialog.ClickAction,
            };
            Targets.Add(vm);
            SavePosition();
            return vm;
        }

        /// <summary>Opens the Edit window for a target and applies the changes
        /// on OK. Returns true if the target was changed.</summary>
        public bool EditTarget(PingTargetViewModel target, Window owner)
        {
            var dialog = CreateEditWindow(target, owner);
            if (dialog == null || ShowEditWindow(dialog) != true) return false;
            if (!Targets.Contains(target)) return false; // deleted meanwhile

            bool definitionChanged = target.Host != dialog.Address || target.Mode != dialog.Mode;
            target.Host = dialog.Address;
            target.Mode = dialog.Mode;
            target.Alias = dialog.Alias;
            target.IntervalSeconds = dialog.IntervalSeconds;
            target.WindowSize = dialog.WindowSize;
            target.TimeoutMs = dialog.TimeoutMs;
            target.ClickAction = dialog.ClickAction;

            // A different address or check method starts from scratch.
            if (definitionChanged) target.ResetHistory();

            SavePosition();
            return true;
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            OpenSettings();
        }

        private SettingsWindow? _settingsWindow;

        private void OpenSettings()
        {
            // Already open (the tray stays clickable while the modal dialog
            // runs): bring the existing window to the front instead of
            // opening a second one.
            if (_settingsWindow != null)
            {
                if (_settingsWindow.WindowState == WindowState.Minimized)
                    _settingsWindow.WindowState = WindowState.Normal;
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(Targets, this)
            {
                Owner = this
            };
            try
            {
                _settingsWindow.ShowDialog();
            }
            finally
            {
                _settingsWindow = null;
            }
            SavePosition();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // A real close (e.g. Alt+F4) must first detach the window from the
            // desktop WorkerW layer so it is not left as an orphaned child.
            _gadgetHelper?.RestoreToDesktopLayer();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            SavePosition();
            _gadgetHelper?.Dispose();
            _gadgetHelper = null;
            _trayIcon?.Dispose();
            base.OnClosed(e);
        }

        /// <summary>Saves window position, options and the target list.</summary>
        public void SavePosition()
        {
            var config = _settingsService.Load();
            config.WindowLeft = Left;
            config.WindowTop = Top;
            config.WindowWidth = Width;
            config.Topmost = Topmost;
            config.ShowIntervalCountdown = ShowIntervalCountdown;
            config.EnableDiagnosticLog = GadgetLog.Enabled;
            // Always write a list (possibly empty) so that "no targets" is
            // persisted and not replaced by the defaults on the next start.
            config.TargetList = Targets.Select(t => new TargetConfig
            {
                Address = t.Host,
                Alias = t.Alias,
                Mode = t.Mode,
                IntervalSeconds = t.IntervalSeconds,
                WindowSize = t.WindowSize,
                TimeoutMs = t.TimeoutMs,
                ClickAction = t.ClickAction,
            }).ToList();
            _settingsService.Save(config);
        }
    }
}
