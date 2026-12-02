using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace ConnectivityGadget.Models
{
    public class PingTargetViewModel : INotifyPropertyChanged
    {
        private string _host = "";
        private string _alias = "";
        private string _mode = "ping";
        private int _intervalSeconds = 1;
        private int _windowSize = 10;
        private int _timeoutMs = TargetConfig.DefaultPingTimeoutMs;
        private DateTime _nextCheckUtc = DateTime.MinValue;
        private DateTime _cycleStartUtc = DateTime.MinValue;
        private Brush _statusColor = Brushes.Gray;
        private DropShadowEffect _glowEffect = new();
        private string _latencyText = "-- ms";
        private string _connectionText = "0%";
        private double _connectionPercent;
        private Brush _lossColor = Brushes.LightGreen;

        public PingTargetViewModel(string host)
        {
            Host = host;
            Mode = TargetConfig.IsUrlAddress(host) ? "url" : "ping";
            _timeoutMs = TargetConfig.DefaultTimeoutMs(Mode);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public string Host
        {
            get => _host;
            set { _host = value; OnPropertyChanged(nameof(Host)); OnPropertyChanged(nameof(DisplayName)); }
        }

        /// <summary>Optional user-defined name for this target (trimmed).</summary>
        public string Alias
        {
            get => _alias;
            set
            {
                _alias = value?.Trim() ?? "";
                OnPropertyChanged(nameof(Alias));
                OnPropertyChanged(nameof(DisplayName));
            }
        }

        /// <summary>Text shown on the gadget: the alias if defined, else the address.</summary>
        public string DisplayName => string.IsNullOrEmpty(_alias) ? _host : _alias;

        /// <summary>"ping" (ICMP) or "url" (HTTP GET). URL mode is auto-detected
        /// for addresses starting with http:// or https://.</summary>
        public string Mode
        {
            get => _mode;
            set
            {
                if (_mode == value) return;
                _mode = value;
                // Samples collected with a different check method are not
                // comparable, so start a fresh rolling window.
                Samples.Clear();
                OnPropertyChanged(nameof(Mode));
                OnPropertyChanged(nameof(IsUrlMode));
            }
        }

        /// <summary>Rolling window of check results (true = success) for THIS
        /// target instance. Kept per instance so removed/re-added or duplicate
        /// addresses never share or inherit history.</summary>
        internal Queue<bool> Samples { get; } = new();

        /// <summary>True while a check for this target is in flight; the
        /// scheduler never starts a second concurrent check.</summary>
        internal bool IsChecking { get; set; }

        public bool IsUrlMode => string.Equals(_mode, "url", StringComparison.OrdinalIgnoreCase);

        /// <summary>Seconds between checks for this target.</summary>
        public int IntervalSeconds
        {
            get => _intervalSeconds;
            set
            {
                int clamped = Math.Max(1, Math.Min(3600, value));
                _intervalSeconds = clamped;
                // A changed interval applies to the current cycle right away:
                // the next check is due one (new) interval after the current
                // cycle started (immediately if that is already past). This is
                // also exactly where the interval countdown line ends.
                if (_cycleStartUtc != DateTime.MinValue)
                    _nextCheckUtc = _cycleStartUtc.AddSeconds(clamped);
                OnPropertyChanged(nameof(IntervalSeconds));
            }
        }

        /// <summary>Number of most-recent checks used for the connection percentage.</summary>
        public int WindowSize
        {
            get => _windowSize;
            set
            {
                int clamped = Math.Max(2, Math.Min(600, value));
                _windowSize = clamped;
                OnPropertyChanged(nameof(WindowSize));
            }
        }

        /// <summary>Timeout in milliseconds for one check of this target
        /// (250-30000). A check that takes longer counts as a failure.</summary>
        public int TimeoutMs
        {
            get => _timeoutMs;
            set
            {
                _timeoutMs = Math.Max(TargetConfig.MinTimeoutMs, Math.Min(TargetConfig.MaxTimeoutMs, value));
                OnPropertyChanged(nameof(TimeoutMs));
            }
        }

        /// <summary>Scheduler: a target is only checked once this UTC time is reached.</summary>
        public DateTime NextCheckUtc
        {
            get => _nextCheckUtc;
            set { _nextCheckUtc = value; }
        }

        /// <summary>UTC time at which the current check cycle started (the
        /// last check start). Drives the interval countdown line.</summary>
        public DateTime CycleStartUtc
        {
            get => _cycleStartUtc;
            set { _cycleStartUtc = value; OnPropertyChanged(nameof(CycleStartUtc)); }
        }

        public Brush StatusColor
        {
            get => _statusColor;
            set { _statusColor = value; OnPropertyChanged(nameof(StatusColor)); }
        }

        public DropShadowEffect GlowEffect
        {
            get => _glowEffect;
            set { _glowEffect = value; OnPropertyChanged(nameof(GlowEffect)); }
        }

        public string LatencyText
        {
            get => _latencyText;
            set { _latencyText = value; OnPropertyChanged(nameof(LatencyText)); }
        }

        public string ConnectionText
        {
            get => _connectionText;
            set { _connectionText = value; OnPropertyChanged(nameof(ConnectionText)); }
        }

        /// <summary>Connection success percentage (0-100) for the progress bar.</summary>
        public double ConnectionPercent
        {
            get => _connectionPercent;
            set { _connectionPercent = value; OnPropertyChanged(nameof(ConnectionPercent)); }
        }

        public Brush LossColor
        {
            get => _lossColor;
            set { _lossColor = value; OnPropertyChanged(nameof(LossColor)); }
        }

        /// <summary>Update after an ICMP ping reply (null/failed => timeout).</summary>
        public void UpdateStatus(PingReply? reply)
        {
            if (reply != null && reply.Status == IPStatus.Success)
            {
                ApplySuccess((int)reply.RoundtripTime);
            }
            else
            {
                ApplyFailure();
            }
        }

        /// <summary>Update after an HTTP URL check. Success is any response
        /// status below 500 (the endpoint answered); latency is the round trip.</summary>
        public void UpdateFromHttpResponse(bool gotResponse, int statusCode, long elapsedMs)
        {
            if (gotResponse && statusCode > 0 && statusCode < 500)
            {
                ApplySuccess((int)elapsedMs);
            }
            else
            {
                ApplyFailure();
            }
        }

        private void ApplySuccess(int latency)
        {
            LatencyText = $"{latency} ms";

            if (latency < 50)
            {
                StatusColor = Brushes.LimeGreen;
                GlowEffect.Color = Colors.LimeGreen;
            }
            else if (latency < 100)
            {
                StatusColor = Brushes.Yellow;
                GlowEffect.Color = Colors.Yellow;
            }
            else
            {
                StatusColor = Brushes.Orange;
                GlowEffect.Color = Colors.Orange;
            }
            GlowEffect.BlurRadius = 10;
            GlowEffect.ShadowDepth = 0;
        }

        private void ApplyFailure()
        {
            LatencyText = "Timeout";
            StatusColor = Brushes.Red;
            GlowEffect.Color = Colors.Red;
            GlowEffect.BlurRadius = 10;
            GlowEffect.ShadowDepth = 0;
        }

        public void UpdateConnection(int connectionPercent)
        {
            ConnectionPercent = connectionPercent;
            ConnectionText = $"{connectionPercent}%";
            if (connectionPercent >= 100) LossColor = Brushes.LightGreen;
            else if (connectionPercent >= 80) LossColor = Brushes.Yellow;
            else LossColor = Brushes.Red;
        }
    }
}
