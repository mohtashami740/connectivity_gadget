using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using ConnectivityGadget.Services;

namespace ConnectivityGadget
{
    /// <summary>Shows version, build time and repository address.</summary>
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            VersionText.Text = AppInfo.Version;
            BuildTimeText.Text = AppInfo.BuildTimeText;
            RepositoryText.Text = AppInfo.RepositoryUrl;

            // Source revision (Git commit). Unknown when not built from Git.
            if (AppInfo.ShortSourceRevision is { } shortRev)
            {
                SourceText.Text = shortRev;
                SourceInfo.ToolTip = AppInfo.SourceRevision;
                if (AppInfo.SourceRevisionUrl is { } commitUrl &&
                    Uri.TryCreate(commitUrl, UriKind.Absolute, out Uri? commitUri))
                    SourceLink.NavigateUri = commitUri;
            }
            else
            {
                SourceInfo.Inlines.Clear();
                SourceInfo.Text = "unknown (not built from a Git checkout)";
                SourceInfo.Foreground = System.Windows.Media.Brushes.Gray;
            }
            if (Uri.TryCreate(AppInfo.RepositoryUrl, UriKind.Absolute, out Uri? uri))
                RepositoryLink.NavigateUri = uri;
        }

        private void RepositoryLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                // Open in the default browser.
                Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open the link: " + ex.Message, "About",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            e.Handled = true;
        }

        private void Ok_Click(object sender, RoutedEventArgs e) => Close();
    }
}
