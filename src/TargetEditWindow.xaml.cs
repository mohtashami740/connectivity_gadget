using System;
using System.Globalization;
using System.Windows;
using ConnectivityGadget.Models;

namespace ConnectivityGadget
{
    /// <summary>
    /// New / Edit target dialog: address, alias, mode, interval, window size,
    /// timeout and the optional click action. OK stays disabled while any
    /// field is invalid; the problem is shown under the field.
    ///
    /// When the effective mode changes (ping ↔ URL, via the address in Auto
    /// mode or the Mode box), the interval and timeout follow the new mode's
    /// defaults, unless the user changed them from the old mode's default.
    /// </summary>
    public partial class TargetEditWindow : Window
    {
        private string _lastMode;
        private bool _loading = true;

        // The "address required" message is only shown once the user has
        // typed in the Address box (a new, empty window shows no error; OK
        // is disabled all the same).
        private bool _addressTouched;

        /// <summary>Results, valid after the dialog returned true.</summary>
        public string Address { get; private set; } = "";
        public string Alias { get; private set; } = "";
        public string Mode { get; private set; } = "ping";
        public int IntervalSeconds { get; private set; }
        public int WindowSize { get; private set; }
        public int TimeoutMs { get; private set; }
        public string ClickAction { get; private set; } = "";

        /// <param name="existing">Target to edit, or null for a new target.</param>
        public TargetEditWindow(PingTargetViewModel? existing = null)
        {
            InitializeComponent();

            DarkYellowDot.Fill = PingTargetViewModel.DarkYellowBrush;
            OrangeDot.Fill = PingTargetViewModel.OrangeBrush;

            if (existing == null)
            {
                _lastMode = "ping";
                IntervalInput.Text = TargetConfig.DefaultIntervalSeconds(_lastMode).ToString(CultureInfo.InvariantCulture);
                WindowInput.Text = TargetConfig.DefaultWindowSize.ToString(CultureInfo.InvariantCulture);
                TimeoutInput.Text = TargetConfig.DefaultTimeoutMs(_lastMode).ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                Title = "Edit target";
                HeaderText.Text = "Edit target";
                AddressInput.Text = existing.Host;
                AliasInput.Text = existing.Alias;
                // Show "Auto" when the stored mode is what Auto would pick.
                ModeCombo.SelectedIndex =
                    existing.Mode == TargetConfig.DetectMode(existing.Host) ? 0
                    : existing.IsUrlMode ? 2 : 1;
                _lastMode = existing.Mode;
                IntervalInput.Text = existing.IntervalSeconds.ToString(CultureInfo.InvariantCulture);
                WindowInput.Text = existing.WindowSize.ToString(CultureInfo.InvariantCulture);
                TimeoutInput.Text = existing.TimeoutMs.ToString(CultureInfo.InvariantCulture);
                ActionInput.Text = existing.ClickAction;
            }

            _loading = false;
            Validate();

            Loaded += (_, _) =>
            {
                AddressInput.Focus();
                AddressInput.SelectAll();
            };
        }

        /// <summary>Mode that applies to the current input (Auto = detected).</summary>
        private string CurrentMode() => ModeCombo.SelectedIndex switch
        {
            1 => "ping",
            2 => "url",
            _ => TargetConfig.DetectMode(AddressInput.Text.Trim()),
        };

        private void Input_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (ReferenceEquals(sender, AddressInput)) _addressTouched = true;

            string mode = CurrentMode();
            if (mode != _lastMode)
            {
                // Follow the new mode's defaults unless the user changed the
                // value away from the old mode's default.
                if (IntervalInput.Text.Trim() == TargetConfig.DefaultIntervalSeconds(_lastMode).ToString(CultureInfo.InvariantCulture))
                    IntervalInput.Text = TargetConfig.DefaultIntervalSeconds(mode).ToString(CultureInfo.InvariantCulture);
                if (TimeoutInput.Text.Trim() == TargetConfig.DefaultTimeoutMs(_lastMode).ToString(CultureInfo.InvariantCulture))
                    TimeoutInput.Text = TargetConfig.DefaultTimeoutMs(mode).ToString(CultureInfo.InvariantCulture);
                _lastMode = mode;
            }

            Validate();
        }

        /// <summary>Checks all fields, shows the messages and enables OK.</summary>
        private bool Validate()
        {
            string address = AddressInput.Text.Trim();
            string mode = CurrentMode();

            string addressError = "";
            bool addressMissing = address.Length == 0;
            if (addressMissing)
            {
                if (_addressTouched)
                    addressError = "Enter an IP address, host name or URL.";
            }
            else if (mode == "url")
            {
                if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    addressError = "URL mode needs a full URL starting with http:// or https://.";
                }
            }
            else if (address.Contains("://"))
            {
                addressError = "Ping mode needs an IP address or host name, not a URL.";
            }
            else if (address.IndexOfAny(new[] { ' ', '\t', '/' }) >= 0)
            {
                addressError = "A host name cannot contain spaces or '/'.";
            }
            AddressError.Text = addressError;

            bool intervalOk = TryRange(IntervalInput.Text, TargetConfig.MinIntervalSeconds, TargetConfig.MaxIntervalSeconds,
                out int interval, out string intervalError);
            IntervalError.Text = intervalError;

            bool windowOk = TryRange(WindowInput.Text, TargetConfig.MinWindowSize, TargetConfig.MaxWindowSize,
                out int window, out string windowError);
            WindowError.Text = windowError;

            bool timeoutOk = TryRange(TimeoutInput.Text, TargetConfig.MinTimeoutMs, TargetConfig.MaxTimeoutMs,
                out int timeout, out string timeoutError);
            TimeoutError.Text = timeoutError;

            UpdateLegend(timeoutOk ? timeout : (int?)null);

            bool valid = !addressMissing && addressError.Length == 0 && intervalOk && windowOk && timeoutOk;
            OkButton.IsEnabled = valid;
            if (valid)
            {
                Address = address;
                Mode = mode;
                IntervalSeconds = interval;
                WindowSize = window;
                TimeoutMs = timeout;
            }
            return valid;
        }

        private static bool TryRange(string text, int min, int max, out int value, out string error)
        {
            if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                error = $"Enter a whole number ({min}-{max}).";
                return false;
            }
            if (value < min || value > max)
            {
                error = $"Must be between {min} and {max}.";
                return false;
            }
            error = "";
            return true;
        }

        /// <summary>Shows the latency limits of the colors for this timeout.</summary>
        private void UpdateLegend(int? timeoutMs)
        {
            Legend.Opacity = timeoutMs.HasValue ? 1.0 : 0.4;
            if (!timeoutMs.HasValue)
            {
                LegendGreen.Text = "< 10 %";
                LegendYellow.Text = "10-30 %";
                LegendDarkYellow.Text = "30-70 %";
                LegendOrange.Text = "70-100 %";
                return;
            }

            int t = timeoutMs.Value;
            string Ms(double fraction) => Math.Round(t * fraction).ToString(CultureInfo.InvariantCulture);
            LegendGreen.Text = $"< {Ms(0.1)} ms";
            LegendYellow.Text = $"< {Ms(0.3)} ms";
            LegendDarkYellow.Text = $"< {Ms(0.7)} ms";
            LegendOrange.Text = $"≤ {t} ms";
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            _addressTouched = true;
            if (!Validate()) return;
            Alias = AliasInput.Text.Trim();
            ClickAction = ActionInput.Text.Trim();
            DialogResult = true;
        }
    }
}
