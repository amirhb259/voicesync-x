using System;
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
        VersionText.Text = version is null ? "Development build — no payload" : $"Version {version} · free & open source";
        PrimaryButton.IsEnabled = version is not null;
        PathBox.Text = _root;
        ShowExisting();
    }

    private void ShowExisting()
    {
        var installed = Installer.InstalledVersion(_root);
        if (installed is null)
        {
            ExistingText.Visibility = Visibility.Collapsed;
            PrimaryButton.Content = "Install";
            return;
        }
        ExistingText.Visibility = Visibility.Visible;
        ExistingText.Text = $"Version {installed} is installed here. It will be kept as a rollback version.";
        PrimaryButton.Content = installed == Installer.PayloadVersion ? "Repair" : "Update";
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose install folder", InitialDirectory = Directory.Exists(_root) ? _root : Path.GetDirectoryName(_root) };
        if (dlg.ShowDialog(this) == true)
        {
            _root = dlg.FolderName.EndsWith("VoiceSyncX", StringComparison.OrdinalIgnoreCase) ? dlg.FolderName : Path.Combine(dlg.FolderName, "VoiceSyncX");
            PathBox.Text = _root;
            ShowExisting();
        }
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
            var answer = MessageBox.Show(this, "VoiceSync X is running. Close it and continue?", "VoiceSync X Setup", MessageBoxButton.OKCancel, MessageBoxImage.Question);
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
            ErrorText.Text = ex.Message;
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
            Stage.Done => LaunchCheck.IsChecked == true ? "Launch" : "Finish",
            Stage.Failed => "Retry",
            _ => PrimaryButton.Content,
        };
        SecondaryButton.Content = stage == Stage.Done ? "Close" : "Cancel";
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        if (_stage != Stage.Installing) Close();
    }
}
