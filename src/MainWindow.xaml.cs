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

            menu.Items.Add(new Separator());

            // Diagnostics: opens the Win+D behavior log file.
            var logItem = new MenuItem { Header = "Open diagnostics log…" };
            logItem.Click += (s, e) => OpenDiagnosticsLog();
            menu.Items.Add(logItem);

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

        /// <summary>Opens the diagnostics log in Notepad (for Win+D troubleshooting).</summary>
        private void OpenDiagnosticsLog()
        {
            try
            {
                GadgetLog.Init();
                if (System.IO.File.Exists(GadgetLog.LogPath))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = GadgetLog.LogPath,
                        UseShellExecute = true
                    });
                else
                    MessageBox.Show($"No log file yet at:\n{GadgetLog.LogPath}",
                        "Diagnostics log", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open log: " + ex.Message,
                    "Diagnostics log", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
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
            Left = config.WindowLeft;
            Top = config.WindowTop;
            Width = config.WindowWidth;

            foreach (var target in config.GetEffectiveTargets())
            {
                var vm = new PingTargetViewModel(target.Address)
                {
                    Alias = target.Alias ?? "",
                    Mode = target.EffectiveMode,
                    IntervalSeconds = target.IntervalSeconds,
                    WindowSize = target.WindowSize,
                    TimeoutMs = target.EffectiveTimeoutMs,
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

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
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
            }).ToList();
            _settingsService.Save(config);
        }
    }
}
