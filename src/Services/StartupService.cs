using System;
using Microsoft.Win32;

namespace ConnectivityGadget.Services
{
    /// <summary>
    /// "Start with Windows" for the current user. The registry is the only
    /// place where this is stored; the installer uses the same value
    /// (installer/ConnectivityGadget.iss).
    /// </summary>
    public static class StartupService
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        // Written by Windows when an entry is switched off in Task Manager or
        // in Settings > Apps > Startup: an odd first byte means "off".
        private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string ValueName = "ConnectivityGadget";

        private static string Command => $"\"{Environment.ProcessPath}\"";

        /// <summary>True if Windows starts this copy of the program at sign-in.</summary>
        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using var run = Registry.CurrentUser.OpenSubKey(RunKey);
                    if (!string.Equals(run?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase))
                        return false;
                    using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                    return approved?.GetValue(ValueName) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0;
                }
                catch (Exception ex)
                {
                    GadgetLog.Write("StartupService: could not read the setting: " + ex.Message);
                    return false;
                }
            }
        }

        /// <summary>Turns the start at sign-in on or off. Throws if the
        /// registry cannot be written.</summary>
        public static void SetEnabled(bool enabled)
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
                run.SetValue(ValueName, Command);
            else
                run.DeleteValue(ValueName, throwOnMissingValue: false);

            // Forget an "off" set in Task Manager, it would win otherwise.
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
