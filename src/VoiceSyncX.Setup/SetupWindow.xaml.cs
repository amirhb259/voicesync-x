using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using VoiceSyncX.Update;

namespace VoiceSyncX.Setup;

public partial class SetupWindow : Window
{
    private enum Stage { Options, Installing, Done, Failed }

    private Stage _stage = Stage.Options;
    private string _root = InstallLayout.DefaultRoot;

    public SetupWindow()
    {
        InitializeComponent();
        var version = Installer.PayloadVersion;
        VersionText.Text = version is null ? "Entwicklungsversion – ohne Anwendung" : $"Version {version} · kostenlos und quelloffen";
        PrimaryButton.IsEnabled = version is not null;
        PathBox.Text = _root;
        ShowExisting();
    }

    private void ShowExisting()
    {
        string? installed = null;
        try { installed = Installer.InstalledVersion(_root); }
        catch { /* unreadable state: treated as a fresh install */ }

        if (installed is null)
        {
            bool safe = Uninstall.IsSafeInstallTarget(_root);
            ExistingText.Visibility = safe ? Visibility.Collapsed : Visibility.Visible;
            ExistingText.Text = "Dieser Ordner enthält bereits andere Dateien. Bitte einen anderen Speicherort wählen.";
            PrimaryButton.Content = "Installieren";
            PrimaryButton.IsEnabled = safe && Installer.HasPayload;
            return;
        }
        ExistingText.Visibility = Visibility.Visible;
        ExistingText.Text = installed == Installer.PayloadVersion
            ? $"Version {installed} ist hier bereits installiert und wird repariert."
            : $"Version {installed} ist installiert und bleibt als Wiederherstellungsversion erhalten.";
        PrimaryButton.Content = installed == Installer.PayloadVersion ? "Reparieren" : "Aktualisieren";
        PrimaryButton.IsEnabled = Installer.HasPayload;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var parent = Path.GetDirectoryName(_root);
        var dlg = new OpenFolderDialog { Title = "Speicherort für VoiceSync X wählen", InitialDirectory = Directory.Exists(parent) ? parent : null };
        if (dlg.ShowDialog(this) == true)
        {
            _root = Installer.NormalizeRoot(dlg.FolderName);
            PathBox.Text = _root;
            ShowExisting();
        }
    }

    private void OnLink(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string url } && url.StartsWith("https://", StringComparison.Ordinal))
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
    }

    private async void OnPrimary(object sender, RoutedEventArgs e)
    {
        switch (_stage)
        {
            case Stage.Options:
            case Stage.Failed:
                await InstallAsync();
                break;
            case Stage.Done:
                if (LaunchCheck.IsChecked == true) Installer.Launch(_root);
                Close();
                break;
        }
    }

    private async Task InstallAsync()
    {
        if (Installer.IsAppRunning(_root))
        {
            var answer = MessageBox.Show(this, "VoiceSync X ist geöffnet. Soll es beendet werden, um fortzufahren?", "VoiceSync X Einrichtung", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (answer != MessageBoxResult.OK) return;
            Installer.CloseRunningApp(_root);
        }

        var options = new InstallOptions
        {
            Root = _root,
            DesktopShortcut = DesktopCheck.IsChecked == true,
            LaunchAfterInstall = LaunchCheck.IsChecked == true,
        };
        SetStage(Stage.Installing);
        var progress = new Progress<(double Fraction, string Status)>(p =>
        {
            ProgressBar.Value = p.Fraction;
            ProgressStatus.Text = p.Status;
        });
        try
        {
            await Task.Run(() => Installer.Install(options, progress));
            SetStage(Stage.Done);
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex is UnauthorizedAccessException
                ? "Zugriff verweigert. Bitte einen Ordner wählen, auf den Sie Schreibzugriff haben."
                : ex.Message;
            SetStage(Stage.Failed);
        }
    }

    private void SetStage(Stage stage)
    {
        _stage = stage;
        OptionsPage.Visibility = stage == Stage.Options ? Visibility.Visible : Visibility.Collapsed;
        ProgressPage.Visibility = stage == Stage.Installing ? Visibility.Visible : Visibility.Collapsed;
        DonePage.Visibility = stage == Stage.Done ? Visibility.Visible : Visibility.Collapsed;
        ErrorPage.Visibility = stage == Stage.Failed ? Visibility.Visible : Visibility.Collapsed;
        bool busy = stage == Stage.Installing;
        PrimaryButton.IsEnabled = !busy;
        SecondaryButton.IsEnabled = !busy;
        CloseButton.IsEnabled = !busy;
        PrimaryButton.Content = stage switch
        {
            Stage.Done => LaunchCheck.IsChecked == true ? "Starten" : "Fertig",
            Stage.Failed => "Erneut versuchen",
            _ => PrimaryButton.Content,
        };
        SecondaryButton.Content = stage == Stage.Done ? "Schließen" : "Abbrechen";
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        if (_stage != Stage.Installing) Close();
    }
}
