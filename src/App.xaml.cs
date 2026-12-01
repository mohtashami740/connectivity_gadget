using System;
using System.Threading;
using System.Windows;

namespace ConnectivityGadget
{
    public partial class App : Application
    {
        private static Mutex? _mutex;

        /// <summary>
        /// Keeps the app alive while it runs minimized to the system tray.
        /// Without this, closing/hiding the last window (e.g. removing all
        /// targets in Settings) would shut the whole application down.
        /// </summary>
        public bool IsTrayActive { get; set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _mutex = new Mutex(true, "ConnectivityGadgetSingleInstance", out bool createdNew);
            if (!createdNew)
            {
                MessageBox.Show("Connectivity Gadget is already running.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }
            base.OnStartup(e);
        }

        /// <summary>Called by the tray "Exit" item so the app really quits.</summary>
        public void ExitFromTray()
        {
            IsTrayActive = false;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
            base.OnExit(e);
        }
    }
}
