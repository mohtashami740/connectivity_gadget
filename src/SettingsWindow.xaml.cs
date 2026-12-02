using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ConnectivityGadget.Models;

namespace ConnectivityGadget
{
    public partial class SettingsWindow : Window
    {
        private readonly ObservableCollection<PingTargetViewModel> _targets;
        private readonly Window? _owner;

        public SettingsWindow(ObservableCollection<PingTargetViewModel> targets, Window? owner = null)
        {
            InitializeComponent();
            _targets = targets;
            _owner = owner;
            TargetList.ItemsSource = _targets;

            // Initialize the "Always on top" option from the gadget's current state.
            TopmostCheck.IsChecked = owner?.Topmost == true;
            CountdownCheck.IsChecked = (owner as MainWindow)?.ShowIntervalCountdown == true;

            // Ready to type a new address right away.
            Loaded += (_, _) => HostInput.Focus();
        }

        /// <summary>Editing a field inside a row selects that row, so "Remove
        /// selected" always acts on the row the user is working on.</summary>
        private void TargetItem_PreviewGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is ListBoxItem item && !item.IsSelected)
            {
                item.IsSelected = true;
            }
        }

        private void TopmostCheck_Click(object sender, RoutedEventArgs e)
        {
            if (_owner is MainWindow gadget)
            {
                gadget.ApplyTopmostSetting(TopmostCheck.IsChecked == true);
            }
        }

        private void CountdownCheck_Click(object sender, RoutedEventArgs e)
        {
            if (_owner is MainWindow gadget)
            {
                gadget.ApplyIntervalCountdownSetting(CountdownCheck.IsChecked == true);
            }
        }

        private void HostInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                AddTarget();
            }
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            AddTarget();
        }

        private void AddTarget()
        {
            string address = HostInput.Text.Trim();
            if (string.IsNullOrEmpty(address))
            {
                return;
            }

            // Mode combo: 0=Auto, 1=Ping, 2=URL
            string mode = ModeCombo.SelectedIndex switch
            {
                1 => "ping",
                2 => "url",
                _ => TargetConfig.IsUrlAddress(address) ? "url" : "ping",
            };

            var vm = new PingTargetViewModel(address)
            {
                Mode = mode,
                Alias = AliasInput.Text,
                TimeoutMs = TargetConfig.DefaultTimeoutMs(mode),
            };
            _targets.Add(vm);
            HostInput.Clear();
            AliasInput.Clear();
            HostInput.Focus();
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (TargetList.SelectedItem is PingTargetViewModel vm)
            {
                int index = _targets.IndexOf(vm);
                _targets.Remove(vm);

                // Keep a row selected (the next one, or the new last one) so
                // several targets can be removed in a row.
                if (_targets.Count > 0)
                {
                    TargetList.SelectedIndex = Math.Min(index, _targets.Count - 1);
                }

                // The gadget stays visible (it shows an empty-state hint when no
                // targets are left); just persist the change right away.
                if (_owner is MainWindow gadget)
                {
                    gadget.SavePosition();
                }
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            if (_owner is MainWindow gadget)
                gadget.ShowAbout(this);
            else
                new AboutWindow { Owner = this }.ShowDialog();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Alias and timeout fields commit on LostFocus. Closing with Esc or
            // the title-bar X does not move focus, so push a pending edit now
            // so it is not lost (the gadget saves settings after this closes).
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox box)
            {
                box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
            }
            base.OnClosing(e);
        }
    }
}
