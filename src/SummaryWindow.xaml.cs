using System;
using System.Windows;
using System.Windows.Threading;
using ConnectivityGadget.Models;

namespace ConnectivityGadget
{
    /// <summary>Live totals of one target (right-click on its row on the gadget).</summary>
    public partial class SummaryWindow : Window
    {
        private readonly DispatcherTimer _timer;
        private PingTargetViewModel _target;

        public SummaryWindow(PingTargetViewModel target)
        {
            InitializeComponent();
            _target = target;
            ShowTarget(target);

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _timer.Tick += (_, _) => UpdateValues();
            _timer.Start();
            Closed += (_, _) => _timer.Stop();
        }

        public PingTargetViewModel Target => _target;

        /// <summary>Switches the window to another target.</summary>
        public void ShowTarget(PingTargetViewModel target)
        {
            _target = target;
            DataContext = target;
            UpdateValues();
        }

        private void UpdateValues()
        {
            var stats = _target.Statistics;
            SentText.Text = stats.Sent.ToString("N0");
            ReceivedText.Text = stats.Received.ToString("N0");
            LossText.Text = stats.LossPercent is { } loss ? $"{loss:0.0} %" : "–";
            JitterText.Text = stats.JitterMs is { } jitter ? $"{jitter:0.0} ms" : "–";
            ElapsedText.Text = TargetStatistics.FormatDuration(stats.Elapsed);
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            _target.Statistics.Reset();
            UpdateValues();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
