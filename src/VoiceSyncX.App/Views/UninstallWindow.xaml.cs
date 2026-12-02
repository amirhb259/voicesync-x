using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using VoiceSyncX.Core;
using VoiceSyncX.Update;

namespace VoiceSyncX.App.Views;

/// <summary>Branded uninstaller (started by "VoiceSyncX.exe --uninstall" from Windows settings).</summary>
public partial class UninstallWindow : Window
{
    private readonly InstallLayout _layout;
    private bool _done;
    private bool _busy;

    public UninstallWindow(InstallLayout layout, string? version)
    {
        InitializeComponent();
        _layout = layout;
        VersionText.Text = version is null ? "Installierte Version" : $"Version {version}";
        PathText.Text = layout.Root;
        PathText.ToolTip = layout.Root;
        long bytes = Uninstall.UserDataBytes();
        var de = CultureInfo.GetCultureInfo("de-DE");
        string size = bytes >= 100L << 20
            ? (bytes / (double)(1L << 30)).ToString("0.0", de) + " GB"
            : Math.Max(1, bytes >> 20).ToString(de) + " MB";
        DataText.Text = bytes > 0
            ? $"Belegt derzeit {size}. Ausgeschaltet bleiben sie für eine spätere Neuinstallation erhalten."
            : "Es sind keine heruntergeladenen Modelle vorhanden.";
    }

    private async void OnPrimary(object sender, RoutedEventArgs e)
    {
        if (_done)
        {
            Close();
            return;
        }

        bool removeData = RemoveDataCheck.IsChecked == true;
        _busy = true;
        ConfirmPage.Visibility = Visibility.Collapsed;
        ProgressPage.Visibility = Visibility.Visible;
        PrimaryButton.IsEnabled = SecondaryButton.IsEnabled = CloseButton.IsEnabled = false;

        try
        {
            // Log first: the log folder lives in the data folder that may be deleted below, and a
            // later log line would create it again.
            Log.Info($"Uninstalling (remove user data: {removeData})");
            await Task.Run(() =>
            {
                Uninstall.StopRunningApp(_layout, exceptProcessId: Environment.ProcessId);
                Uninstall.RemoveRegistrationAndShortcuts();
                Uninstall.RemoveInstalledFiles(_layout, keepDirectory: AppContext.BaseDirectory);
                if (removeData) Uninstall.RemoveUserData();
            });
            // Removes this version folder, the launcher and an empty root once this process has exited.
            Uninstall.ScheduleFinalCleanup(_layout, ownAppDirectory: AppContext.BaseDirectory);

            DoneText.Text = removeData
                ? "Programm, Modelle und Einstellungen wurden gelöscht."
                : $"Ihre Modelle und Einstellungen wurden behalten ({Uninstall.LocalDataDirectory}).";
            ProgressPage.Visibility = Visibility.Collapsed;
            DonePage.Visibility = Visibility.Visible;
            Headline.Text = "Deinstallation abgeschlossen";
            PrimaryButton.Style = (Style)FindResource("PrimaryButton");
            PrimaryButton.Content = "Schließen";
            PrimaryButton.IsEnabled = CloseButton.IsEnabled = true;
            SecondaryButton.Visibility = Visibility.Collapsed;
            _done = true;
        }
        catch (Exception ex)
        {
            Log.Error("Uninstall failed", ex);
            ProgressText.Text = $"Die Deinstallation konnte nicht abgeschlossen werden: {UserMessages.Describe(ex)}";
            PrimaryButton.Style = (Style)FindResource(typeof(System.Windows.Controls.Button));
            PrimaryButton.Content = "Schließen";
            PrimaryButton.IsEnabled = CloseButton.IsEnabled = true;
            _done = true;
        }
        finally
        {
            _busy = false;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        if (!_busy) Close();
    }
}
