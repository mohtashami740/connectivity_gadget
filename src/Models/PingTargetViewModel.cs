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
        private string _clickAction = "";
        private int _intervalSeconds = TargetConfig.DefaultPingIntervalSeconds;
        private int _windowSize = TargetConfig.DefaultWindowSize;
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
            Mode = TargetConfig.DetectMode(host);
            _intervalSeconds = TargetConfig.DefaultIntervalSeconds(Mode);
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
            set
            {
                _host = value?.Trim() ?? "";
                OnPropertyChanged(nameof(Host));
                OnPropertyChanged(nameof(DisplayName));
                OnPropertyChanged(nameof(ToolTipText));
            }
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

        /// <summary>Optional command run when the target is double-clicked on the
        /// gadget (%s = address, %a = alias). Empty = no action.</summary>
        public string ClickAction
        {
            get => _clickAction;
            set
            {
                _clickAction = value?.Trim() ?? "";
                OnPropertyChanged(nameof(ClickAction));
                OnPropertyChanged(nameof(HasClickAction));
                OnPropertyChanged(nameof(ToolTipText));
            }
        }

        public bool HasClickAction => _clickAction.Length > 0;

        /// <summary>Tooltip of the target's row on the gadget.</summary>
        public string ToolTipText =>
            (HasClickAction ? _host + "\nDouble-click: " + _clickAction : _host) + "\nRight-click: summary";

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
                Generation++;
                OnPropertyChanged(nameof(Mode));
                OnPropertyChanged(nameof(IsUrlMode));
            }
        }

        /// <summary>Rolling window of check results (true = success) for THIS
        /// target instance. Kept per instance so removed/re-added or duplicate
        /// addresses never share or inherit history.</summary>
        internal Queue<bool> Samples { get; } = new();

        /// <summary>Totals shown in the Summary window.</summary>
        public TargetStatistics Statistics { get; } = new();

        /// <summary>Incremented whenever the address or mode changes. A check
        /// started under an older generation discards its result.</summary>
        internal int Generation { get; private set; }

        /// <summary>
        /// Forgets all results (after the address or mode was edited): clears
        /// the rolling window and the displayed status, and makes the target
        /// due for an immediate check. A check still running for the old
        /// definition discards its result.
        /// </summary>
        public void ResetHistory()
        {
            Generation++;
            Samples.Clear();
            Statistics.Reset();
            StatusColor = Brushes.Gray;
            GlowEffect.Color = Colors.Gray;
            LatencyText = "-- ms";
            UpdateConnection(0);
            _nextCheckUtc = DateTime.MinValue;
        }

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
                int clamped = Math.Max(TargetConfig.MinIntervalSeconds, Math.Min(TargetConfig.MaxIntervalSeconds, value));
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
                int clamped = Math.Max(TargetConfig.MinWindowSize, Math.Min(TargetConfig.MaxWindowSize, value));
                _windowSize = clamped;
                OnPropertyChanged(nameof(WindowSize));
            }
        }

        /// <summary>Timeout in milliseconds for one check of this target
        /// (50-30000). A check that takes longer counts as a failure; the
        /// status colors are relative to it.</summary>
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

        /// <summary>"Dark yellow" status color (between yellow and orange).</summary>
        public static readonly SolidColorBrush DarkYellowBrush = CreateFrozen(Color.FromRgb(0xC8, 0xA0, 0x00));

        /// <summary>Orange status color, a clearly redder orange than dark yellow.</summary>
        public static readonly SolidColorBrush OrangeBrush = CreateFrozen(Color.FromRgb(0xFF, 0x7A, 0x00));

        private static SolidColorBrush CreateFrozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Status color of a successful check, relative to the timeout:
        /// below 10 % green, 10-30 % yellow, 30-70 % dark yellow, from 70 %
        /// up to the timeout orange. (Slower than the timeout = failure = red.)
        /// </summary>
        public static SolidColorBrush ColorForLatency(long latencyMs, int timeoutMs)
        {
            double percent = timeoutMs > 0 ? latencyMs * 100.0 / timeoutMs : 0;
            if (percent < 10) return Brushes.LimeGreen;
            if (percent < 30) return Brushes.Yellow;
            if (percent < 70) return DarkYellowBrush;
            return OrangeBrush;
        }

        private void ApplySuccess(int latency)
        {
            Statistics.AddSuccess(latency);
            LatencyText = $"{latency} ms";

            var brush = ColorForLatency(latency, _timeoutMs);
            StatusColor = brush;
            GlowEffect.Color = brush.Color;
            GlowEffect.BlurRadius = 10;
            GlowEffect.ShadowDepth = 0;
        }

        private void ApplyFailure()
        {
            Statistics.AddFailure();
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
