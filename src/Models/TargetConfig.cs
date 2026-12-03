namespace ConnectivityGadget.Models
{
    /// <summary>
    /// Persisted definition of a monitored target. Supports both classic ICMP
    /// ping and HTTP(S) URL checks, with per-target interval, window size and timeout.
    /// </summary>
    public class TargetConfig
    {
        /// <summary>Host/IP for ping mode, or full URL (http:// or https://) for URL mode.</summary>
        public string Address { get; set; } = "";

        /// <summary>Optional display name shown on the gadget instead of the
        /// address. Empty = show the address.</summary>
        public string Alias { get; set; } = "";

        /// <summary>"ping" or "url". When empty it is auto-detected from the address.</summary>
        public string Mode { get; set; } = "";

        /// <summary>Seconds between checks for this target. 0 (or missing) means
        /// the mode default: 5 s ping, 30 s URL.</summary>
        public int IntervalSeconds { get; set; }

        /// <summary>Number of most-recent checks used for the connection percentage (default 10).</summary>
        public int WindowSize { get; set; } = DefaultWindowSize;

        /// <summary>Timeout in milliseconds for one check. 0 (or missing in older
        /// settings files) means the mode default: 200 ms ping, 600 ms URL.</summary>
        public int TimeoutMs { get; set; }

        /// <summary>Optional command run when the target is double-clicked on the
        /// gadget, e.g. "putty -ssh %s" (%s = address, %a = alias). Empty = none.</summary>
        public string ClickAction { get; set; } = "";

        public const int MinIntervalSeconds = 1;
        public const int MaxIntervalSeconds = 3600;
        public const int DefaultPingIntervalSeconds = 5;
        public const int DefaultUrlIntervalSeconds = 30;

        public const int MinWindowSize = 2;
        public const int MaxWindowSize = 600;
        public const int DefaultWindowSize = 10;

        public const int MinTimeoutMs = 50;
        public const int MaxTimeoutMs = 30000;
        public const int DefaultPingTimeoutMs = 200;
        public const int DefaultUrlTimeoutMs = 600;

        private static bool IsUrlMode(string mode) =>
            string.Equals(mode, "url", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Default interval for a mode ("ping" or "url").</summary>
        public static int DefaultIntervalSeconds(string mode) =>
            IsUrlMode(mode) ? DefaultUrlIntervalSeconds : DefaultPingIntervalSeconds;

        /// <summary>Default timeout for a mode ("ping" or "url").</summary>
        public static int DefaultTimeoutMs(string mode) =>
            IsUrlMode(mode) ? DefaultUrlTimeoutMs : DefaultPingTimeoutMs;

        /// <summary>Configured interval, or the mode default when not set.</summary>
        public int EffectiveIntervalSeconds =>
            IntervalSeconds > 0 ? IntervalSeconds : DefaultIntervalSeconds(EffectiveMode);

        /// <summary>Configured timeout, or the mode default when not set.</summary>
        public int EffectiveTimeoutMs =>
            TimeoutMs > 0 ? TimeoutMs : DefaultTimeoutMs(EffectiveMode);

        /// <summary>Effective mode, auto-detecting http(s):// addresses as URL checks.</summary>
        public string EffectiveMode
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Mode) &&
                    (Mode.Equals("ping", System.StringComparison.OrdinalIgnoreCase) ||
                     Mode.Equals("url", System.StringComparison.OrdinalIgnoreCase)))
                {
                    return Mode.ToLowerInvariant();
                }
                return IsUrlAddress(Address) ? "url" : "ping";
            }
        }

        /// <summary>Mode used for an address when the mode is "Auto".</summary>
        public static string DetectMode(string address) => IsUrlAddress(address) ? "url" : "ping";

        public static bool IsUrlAddress(string address)
        {
            return !string.IsNullOrWhiteSpace(address) &&
                   (address.StartsWith("http://", System.StringComparison.OrdinalIgnoreCase) ||
                    address.StartsWith("https://", System.StringComparison.OrdinalIgnoreCase));
        }
    }
}
