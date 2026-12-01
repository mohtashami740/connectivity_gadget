using System.Collections.Generic;

namespace ConnectivityGadget.Models
{
    /// <summary>
    /// Persisted definition of a monitored target. Supports both classic ICMP
    /// ping and HTTP(S) URL checks, with per-target interval and window size.
    /// </summary>
    public class TargetConfig
    {
        /// <summary>Host/IP for ping mode, or full URL (http:// or https://) for URL mode.</summary>
        public string Address { get; set; } = "";

        /// <summary>"ping" or "url". When empty it is auto-detected from the address.</summary>
        public string Mode { get; set; } = "";

        /// <summary>Seconds between checks for this target (default 1).</summary>
        public int IntervalSeconds { get; set; } = 1;

        /// <summary>Number of most-recent checks used for the connection percentage (default 10).</summary>
        public int WindowSize { get; set; } = 10;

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
