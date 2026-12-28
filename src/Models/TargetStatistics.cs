using System;

namespace ConnectivityGadget.Models
{
    /// <summary>
    /// Totals of one target since the gadget was started or since the last
    /// reset (Summary window). Independent of the rolling window behind the
    /// connection percentage. Not saved.
    /// </summary>
    public class TargetStatistics
    {
        private readonly Func<long> _clockMs;
        private long _startMs;
        private int? _lastLatencyMs;
        private long _jitterSumMs;
        private long _jitterCount;

        /// <param name="clockMs">Millisecond clock; by default the system
        /// uptime, which does not jump when the date or time is changed.</param>
        public TargetStatistics(Func<long>? clockMs = null)
        {
            _clockMs = clockMs ?? (() => Environment.TickCount64);
            _startMs = _clockMs();
        }

        /// <summary>Completed checks (a running check is not counted yet).</summary>
        public long Sent { get; private set; }

        /// <summary>Successful checks.</summary>
        public long Received { get; private set; }

        /// <summary>Time since the start or the last reset.</summary>
        public TimeSpan Elapsed => TimeSpan.FromMilliseconds(_clockMs() - _startMs);

        /// <summary>Share of failed checks (0-100); null before the first check.</summary>
        public double? LossPercent => Sent == 0 ? null : (Sent - Received) * 100.0 / Sent;

        /// <summary>Jitter: average difference between the latencies of
        /// successive replies; null before the second reply.</summary>
        public double? JitterMs => _jitterCount == 0 ? null : (double)_jitterSumMs / _jitterCount;

        public void AddSuccess(int latencyMs)
        {
            Sent++;
            Received++;
            if (_lastLatencyMs is { } last)
            {
                _jitterSumMs += Math.Abs(latencyMs - last);
                _jitterCount++;
            }
            _lastLatencyMs = latencyMs;
        }

        public void AddFailure() => Sent++;

        public void Reset()
        {
            Sent = 0;
            Received = 0;
            _lastLatencyMs = null;
            _jitterSumMs = 0;
            _jitterCount = 0;
            _startMs = _clockMs();
        }

        /// <summary>DD:HH:MM:SS (more digits for 100 days and longer).</summary>
        public static string FormatDuration(TimeSpan time) =>
            $"{(int)time.TotalDays:00}:{time.Hours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }
}
