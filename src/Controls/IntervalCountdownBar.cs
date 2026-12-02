using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ConnectivityGadget.Controls
{
    /// <summary>
    /// Thin line that is full when a target's check cycle starts and shrinks
    /// to zero at the end of the target's interval. Its color is the
    /// <see cref="Border.Background"/> (bound to the target's status color).
    ///
    /// The shrinking is a WPF animation of a ScaleTransform, restarted
    /// whenever a new cycle starts or the interval changes. The animation is
    /// limited to <see cref="FrameRate"/> frames per second because the
    /// gadget is a transparent (layered) window, which WPF redraws on the CPU.
    /// While the bar is not visible (option off) no animation runs.
    /// </summary>
    public class IntervalCountdownBar : Border
    {
        /// <summary>Maximum animation frame rate (frames per second).</summary>
        public const int FrameRate = 20;

        private readonly ScaleTransform _scale = new(0, 1);

        public IntervalCountdownBar()
        {
            RenderTransformOrigin = new Point(0, 0.5); // shrink toward the left
            RenderTransform = _scale;
            IsVisibleChanged += (_, _) => Restart();
        }

        /// <summary>UTC time at which the current check cycle started.</summary>
        public DateTime CycleStartUtc
        {
            get => (DateTime)GetValue(CycleStartUtcProperty);
            set => SetValue(CycleStartUtcProperty, value);
        }

        public static readonly DependencyProperty CycleStartUtcProperty =
            DependencyProperty.Register(nameof(CycleStartUtc), typeof(DateTime), typeof(IntervalCountdownBar),
                new PropertyMetadata(DateTime.MinValue, OnCycleChanged));

        /// <summary>Length of the cycle (the target's interval) in seconds.</summary>
        public int CycleSeconds
        {
            get => (int)GetValue(CycleSecondsProperty);
            set => SetValue(CycleSecondsProperty, value);
        }

        public static readonly DependencyProperty CycleSecondsProperty =
            DependencyProperty.Register(nameof(CycleSeconds), typeof(int), typeof(IntervalCountdownBar),
                new PropertyMetadata(1, OnCycleChanged));

        private static void OnCycleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
            => ((IntervalCountdownBar)d).Restart();

        private void Restart()
        {
            // Stop any running animation (keeps the current base value).
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);

            if (!IsVisible || CycleStartUtc == DateTime.MinValue)
            {
                _scale.ScaleX = 0;
                return;
            }

            double total = Math.Max(1, CycleSeconds);
            double remaining = (CycleStartUtc.AddSeconds(total) - DateTime.UtcNow).TotalSeconds;
            if (remaining <= 0)
            {
                // Interval over but the next check has not started yet (e.g. a
                // slow check still running): stay empty until it starts.
                _scale.ScaleX = 0;
                return;
            }

            double from = Math.Min(1.0, remaining / total);
            var animation = new DoubleAnimation(from, 0.0, TimeSpan.FromSeconds(remaining))
            {
                FillBehavior = FillBehavior.HoldEnd,
            };
            Timeline.SetDesiredFrameRate(animation, FrameRate);
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        }
    }
}
