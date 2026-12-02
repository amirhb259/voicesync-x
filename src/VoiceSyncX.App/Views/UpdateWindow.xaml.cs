using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media.Animation;
using VoiceSyncX.App.Services;
using VoiceSyncX.Core;
using VoiceSyncX.Update;

namespace VoiceSyncX.App.Views;

/// <summary>Custom update overlay (toast in the bottom-right corner). Never steals focus from a game.</summary>
public partial class UpdateWindow : Window
{
    private readonly UpdateService _service;
    private readonly UpdateManifest _manifest;
    private CancellationTokenSource? _cts;
    private bool _installing;

    public UpdateWindow(UpdateService service, UpdateManifest manifest)
    {
        InitializeComponent();
        _service = service;
        _manifest = manifest;
        var mb = (manifest.Package.Size / 1048576.0).ToString("0", CultureInfo.GetCultureInfo("de-DE"));
        TitleText.Text = $"VoiceSync X {manifest.Version}";
        SubtitleText.Text = $"Installiert: {service.CurrentVersion.ToString(3)} · {mb} MB · signiert";
        NotesList.ItemsSource = ReleaseNotes.Summarize(manifest.Notes);
        if (!service.IsInstalled)
        {
            InstallButton.Content = "Zur Download-Seite";
            SubtitleText.Text += " · portable Ausführung";
        }
        Loaded += (_, _) =>
        {
            PlaceBottomRight();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
            Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        };
    }

    public event Action<string>? Skipped;

    /// <summary>0 = download, 1 = verify, 2 = install. Done steps turn mint, the active one bright.</summary>
    private void SetStep(int step)
    {
        var steps = new[] { Step1, Step2, Step3 };
        for (int i = 0; i < steps.Length; i++)
        {
            steps[i].Foreground = (System.Windows.Media.Brush)FindResource(i < step ? "AccentBrush" : i == step ? "TextBrush" : "TextFaintBrush");
            steps[i].FontWeight = i == step ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void PlaceBottomRight()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - ActualWidth - 4;
        Top = wa.Bottom - ActualHeight - 4;
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        if (!_service.IsInstalled)
        {
            Process.Start(new ProcessStartInfo(_service.ReleasesPage) { UseShellExecute = true })?.Dispose();
            Close();
            return;
        }

        _installing = true;
        InstallButton.IsEnabled = false;
        SkipButton.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        KickerText.Text = "WIRD AKTUALISIERT";
        KickerText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
        Progress.IsIndeterminate = false;
        Progress.Value = 0;
        SetStep(0);
        LaterButton.Content = "Abbrechen";
        _cts = new CancellationTokenSource();
        try
        {
            var de = CultureInfo.GetCultureInfo("de-DE");
            double totalMb = _manifest.Package.Size / 1048576.0;
            ProgressText.Text = "Verbindung wird aufgebaut …";
            var progress = new Progress<double>(p =>
            {
                Progress.Value = p;
                ProgressText.Text = $"{(p * totalMb).ToString("0", de)} von {totalMb.ToString("0", de)} MB · {p.ToString("P0", de)}";
                if (p >= 1) { SetStep(1); ProgressText.Text = "Signatur und Prüfsumme werden geprüft …"; }
            });
            var package = await _service.DownloadAsync(_manifest, progress, _cts.Token);
            SetStep(2);
            Progress.IsIndeterminate = true;
            ProgressText.Text = "Signatur und Prüfsumme bestätigt · wird installiert …";
            LaterButton.IsEnabled = false;
            await _service.InstallAndRestartAsync(package, _manifest);
        }
        catch (OperationCanceledException)
        {
            Close();
        }
        catch (Exception ex)
        {
            Log.Error("Update failed", ex);
            ProgressPanel.Visibility = Visibility.Collapsed;
            Progress.IsIndeterminate = false;
            KickerText.Text = "UPDATE NICHT INSTALLIERT";
            KickerText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
            ErrorText.Text = ex is UpdateVerificationException
                ? $"Update abgelehnt: {ex.Message}"
                : $"Update fehlgeschlagen: {UserMessages.Describe(ex)}";
            ErrorPanel.Visibility = Visibility.Visible;
            InstallButton.Content = "Erneut versuchen";
            InstallButton.IsEnabled = true;
            LaterButton.Content = "Schließen";
            LaterButton.IsEnabled = true;
        }
        finally
        {
            _installing = false;
        }
    }

    private void OnLater(object sender, RoutedEventArgs e)
    {
        if (_installing && !LaterButton.IsEnabled) return;
        _cts?.Cancel();
        Close();
    }

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        Skipped?.Invoke(_manifest.Version);
        Close();
    }
}
