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

            // Initialize the options from the gadget's current state.
            StartupCheck.IsChecked = Services.StartupService.IsEnabled;
            TopmostCheck.IsChecked = owner?.Topmost == true;
            CountdownCheck.IsChecked = (owner as MainWindow)?.ShowIntervalCountdown == true;
            DiagnosticLogCheck.IsChecked = (owner as MainWindow)?.DiagnosticLogEnabled == true;
            DiagnosticLogCaption.Text += "\nLog file: " + Services.GadgetLog.LogPath;

            Loaded += (_, _) =>
            {
                if (_targets.Count > 0) TargetList.SelectedIndex = 0;
                TargetList.Focus();
            };
        }

        private MainWindow? Gadget => _owner as MainWindow;

        private void StartupCheck_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Services.StartupService.SetEnabled(StartupCheck.IsChecked == true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not change \"Start with Windows\":\n\n" + ex.Message,
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            StartupCheck.IsChecked = Services.StartupService.IsEnabled;
        }

        private void OpenSettingsFile_Click(object sender, RoutedEventArgs e)
        {
            Gadget?.OpenSettingsFile(this);
        }

        private void TopmostCheck_Click(object sender, RoutedEventArgs e)
        {
            Gadget?.ApplyTopmostSetting(TopmostCheck.IsChecked == true);
        }

        private void CountdownCheck_Click(object sender, RoutedEventArgs e)
        {
            Gadget?.ApplyIntervalCountdownSetting(CountdownCheck.IsChecked == true);
        }

        private void DiagnosticLogCheck_Click(object sender, RoutedEventArgs e)
        {
            Gadget?.ApplyDiagnosticLogSetting(DiagnosticLogCheck.IsChecked == true);
        }

        private void OpenLog_Click(object sender, RoutedEventArgs e)
        {
            Gadget?.OpenDiagnosticsLog(this);
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            var vm = Gadget?.NewTarget(this);
            if (vm != null)
            {
                TargetList.SelectedItem = vm;
                TargetList.ScrollIntoView(vm);
            }
            TargetList.Focus();
        }

        private void Edit_Click(object sender, RoutedEventArgs e) => EditSelected();

        private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelected();

        private void TargetItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBoxItem { DataContext: PingTargetViewModel vm })
            {
                TargetList.SelectedItem = vm;
                EditSelected();
                e.Handled = true;
            }
        }

        private void TargetList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && TargetList.SelectedItem != null)
            {
                EditSelected();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete && TargetList.SelectedItem != null)
            {
                DeleteSelected();
                e.Handled = true;
            }
        }

        private void EditSelected()
        {
            if (TargetList.SelectedItem is PingTargetViewModel vm)
            {
                Gadget?.EditTarget(vm, this);
                TargetList.Focus();
            }
        }

        private void DeleteSelected()
        {
            if (TargetList.SelectedItem is not PingTargetViewModel vm) return;

            var answer = MessageBox.Show(this,
                $"Delete target \"{vm.DisplayName}\"?" +
                (vm.DisplayName != vm.Host ? $"\n\nAddress: {vm.Host}" : ""),
                "Delete target", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;

            int index = _targets.IndexOf(vm);
            _targets.Remove(vm);

            // Keep a row selected (the next one, or the new last one) so
            // several targets can be deleted in a row.
            if (_targets.Count > 0)
            {
                TargetList.SelectedIndex = Math.Min(index, _targets.Count - 1);
            }
            TargetList.Focus();

            // The gadget stays visible (it shows an empty-state hint when no
            // targets are left); just persist the change right away.
            Gadget?.SavePosition();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            if (Gadget != null)
                Gadget.ShowAbout(this);
            else
                new AboutWindow { Owner = this }.ShowDialog();
        }
    }
}
