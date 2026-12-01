using System;
using System.Threading;
using System.Windows;

namespace ConnectivityGadget
{
    public partial class App : Application
    {
        private static Mutex? _mutex;
        private static bool _ownsMutex;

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
            _ownsMutex = createdNew;
            if (!createdNew)
            {
                // Another instance owns the mutex: do not create any window and
                // do not release a mutex we never acquired (see OnExit).
                _mutex.Dispose();
                _mutex = null;
                MessageBox.Show("Connectivity Gadget is already running.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }
            base.OnStartup(e);

            // The main window is created here (not via StartupUri) so that a
            // second instance never instantiates it.
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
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
            // ReleaseMutex throws if this process does not own the mutex, so
            // only the instance that actually acquired it releases it.
            if (_ownsMutex && _mutex != null)
            {
                try { _mutex.ReleaseMutex(); }
                catch (ApplicationException) { /* not owned by this thread */ }
                _ownsMutex = false;
            }
            _mutex?.Dispose();
            _mutex = null;
            base.OnExit(e);
        }
    }
}
