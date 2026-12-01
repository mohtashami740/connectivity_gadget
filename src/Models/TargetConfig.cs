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

        /// <summary>Seconds between checks for this target (default 1).</summary>
        public int IntervalSeconds { get; set; } = 1;

        /// <summary>Number of most-recent checks used for the connection percentage (default 10).</summary>
        public int WindowSize { get; set; } = 10;

        /// <summary>Timeout in milliseconds for one check. 0 (or missing in older
        /// settings files) means the mode default: 1000 ms ping, 5000 ms URL.</summary>
        public int TimeoutMs { get; set; }

        public const int MinTimeoutMs = 250;
        public const int MaxTimeoutMs = 30000;
        public const int DefaultPingTimeoutMs = 1000;
        public const int DefaultUrlTimeoutMs = 5000;

        /// <summary>Default timeout for a mode ("ping" or "url").</summary>
        public static int DefaultTimeoutMs(string mode) =>
            string.Equals(mode, "url", System.StringComparison.OrdinalIgnoreCase)
                ? DefaultUrlTimeoutMs
                : DefaultPingTimeoutMs;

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

        public static bool IsUrlAddress(string address)
        {
            return !string.IsNullOrWhiteSpace(address) &&
                   (address.StartsWith("http://", System.StringComparison.OrdinalIgnoreCase) ||
                    address.StartsWith("https://", System.StringComparison.OrdinalIgnoreCase));
        }
    }
}
