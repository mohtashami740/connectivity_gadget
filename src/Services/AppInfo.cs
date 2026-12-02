using System;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace ConnectivityGadget.Services
{
    /// <summary>
    /// Application information embedded at build time (see the csproj):
    /// version from &lt;Version&gt;, build time and repository URL from
    /// AssemblyMetadata attributes.
    /// </summary>
    public static class AppInfo
    {
        private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

        /// <summary>Version as MAJOR.MINOR.PATCH.</summary>
        public static string Version =>
            Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

        /// <summary>Local time at which this build was compiled, or null if unknown.</summary>
        public static DateTime? BuildTime
        {
            get
            {
                string? value = Metadata("BuildTimeUtc");
                return DateTime.TryParse(value, CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind, out DateTime utc)
                    ? utc.ToLocalTime()
                    : null;
            }
        }

        /// <summary>Build time formatted for display ("yyyy-MM-dd HH:mm:ss", local time).</summary>
        public static string BuildTimeText =>
            BuildTime?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "unknown";

        /// <summary>Source repository URL.</summary>
        public static string RepositoryUrl =>
            Metadata("RepositoryUrl") ?? "https://github.com/mohtashami740/connectivity_gadget";

        private static string? Metadata(string key) =>
            Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == key)?.Value is { Length: > 0 } v ? v : null;
    }
}
