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

        /// <summary>
        /// Full Git commit (SHA) the program was built from, or null when it
        /// was not built from a Git checkout. The .NET SDK appends it to the
        /// informational version ("1.9.0+&lt;sha&gt;", from SourceRevisionId /
        /// Source Link); the GitHub workflows also pass it explicitly.
        /// </summary>
        public static string? SourceRevision
        {
            get
            {
                string? info = Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                    ?.InformationalVersion;
                int plus = info?.IndexOf('+') ?? -1;
                if (info == null || plus < 0) return null;
                string revision = info[(plus + 1)..].Trim();
                return revision.Length > 0 ? revision : null;
            }
        }

        /// <summary>Short (7-character) commit for display, or null.</summary>
        public static string? ShortSourceRevision =>
            SourceRevision is { Length: > 7 } r ? r[..7] : SourceRevision;

        /// <summary>Link to the commit on the repository, or null if the
        /// revision is not a plain commit hash.</summary>
        public static string? SourceRevisionUrl =>
            SourceRevision is { } r && r.Length >= 7 && r.All(Uri.IsHexDigit)
                ? $"{RepositoryUrl.TrimEnd('/')}/commit/{r}"
                : null;

        /// <summary>Source repository URL.</summary>
        public static string RepositoryUrl =>
            Metadata("RepositoryUrl") ?? "https://github.com/mohtashami740/connectivity_gadget";

        private static string? Metadata(string key) =>
            Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == key)?.Value is { Length: > 0 } v ? v : null;
    }
}
