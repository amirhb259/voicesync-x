using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using VoiceSyncX.App.Services;
using VoiceSyncX.Core;
using VoiceSyncX.Update;

namespace VoiceSyncX.App.Views;

/// <summary>Custom update overlay (bottom-right toast). Never steals focus from a game.</summary>
public partial class UpdateWindow : Window
{
    private readonly UpdateService _service;
    private readonly UpdateManifest _manifest;
    private CancellationTokenSource? _cts;

    public UpdateWindow(UpdateService service, UpdateManifest manifest)
    {
        InitializeComponent();
        _service = service;
        _manifest = manifest;
        TitleText.Text = $"VoiceSync X {manifest.Version} is available";
        SubtitleText.Text = $"You have {service.CurrentVersion.ToString(3)} · signed update · {manifest.Package.Size / 1048576.0:0} MB";
        NotesText.Text = string.IsNullOrWhiteSpace(manifest.Notes) ? "Bug fixes and improvements." : manifest.Notes.Replace("\r", "").Replace("\n- ", " • ").Replace("- ", "• ").Trim();
        if (!service.IsInstalled)
        {
            InstallButton.Content = "Open download page";
            SubtitleText.Text += " · portable copy";
        }
        Loaded += (_, _) => PlaceBottomRight();
    }

    public event Action<string>? Skipped;

    private void PlaceBottomRight()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - ActualWidth - 8;
        Top = wa.Bottom - ActualHeight - 8;
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        if (!_service.IsInstalled)
        {
            Process.Start(new ProcessStartInfo(_service.ReleasesPage) { UseShellExecute = true });
            Close();
            return;
        }

        InstallButton.IsEnabled = false;
        SkipButton.Visibility = Visibility.Collapsed;
        ErrorText.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        LaterButton.Content = "Cancel";
        _cts = new CancellationTokenSource();
        try
        {
            ProgressText.Text = "Downloading…";
            var progress = new Progress<double>(p =>
            {
                Progress.Value = p;
                ProgressText.Text = $"Downloading… {p:P0}";
            });
            var package = await _service.DownloadAsync(_manifest, progress, _cts.Token);
            ProgressText.Text = "Signature and SHA-256 verified · installing…";
            LaterButton.IsEnabled = false;
            await System.Threading.Tasks.Task.Delay(300);
            _service.InstallAndRestart(package, _manifest);
        }
        catch (OperationCanceledException)
        {
            Close();
        }
        catch (Exception ex)
        {
            Log.Error("Update failed", ex);
            ProgressPanel.Visibility = Visibility.Collapsed;
            ErrorText.Text = ex is UpdateVerificationException
                ? $"Update rejected: {ex.Message}"
                : $"Update failed: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            InstallButton.Content = "Retry";
            InstallButton.IsEnabled = true;
            LaterButton.Content = "Close";
            LaterButton.IsEnabled = true;
        }
    }

    private void OnLater(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Close();
    }

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        Skipped?.Invoke(_manifest.Version);
        Close();
    }
}
