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
        TitleText.Text = $"VoiceSync X {manifest.Version} ist verfügbar";
        SubtitleText.Text = $"Installiert: {service.CurrentVersion.ToString(3)} · signiert · {mb} MB";
        NotesText.Text = Summarize(manifest.Notes);
        if (!service.IsInstalled)
        {
            InstallButton.Content = "Download-Seite öffnen";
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

    private static string Summarize(string notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return "Fehlerbehebungen und Verbesserungen.";
        var lines = notes.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var bullets = new System.Collections.Generic.List<string>();
        foreach (var l in lines)
        {
            if (l.StartsWith('#')) continue;
            bullets.Add(l.TrimStart('-', '*', ' '));
            if (bullets.Count == 3) break;
        }
        return string.Join("  ·  ", bullets);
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
        ErrorText.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        LaterButton.Content = "Abbrechen";
        _cts = new CancellationTokenSource();
        try
        {
            ProgressText.Text = "Wird heruntergeladen …";
            var progress = new Progress<double>(p =>
            {
                Progress.Value = p;
                ProgressText.Text = $"Wird heruntergeladen … {p.ToString("P0", CultureInfo.GetCultureInfo("de-DE"))}";
            });
            var package = await _service.DownloadAsync(_manifest, progress, _cts.Token);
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
            ErrorText.Text = ex is UpdateVerificationException
                ? $"Update abgelehnt: {ex.Message}"
                : $"Update fehlgeschlagen: {UserMessages.Describe(ex)}";
            ErrorText.Visibility = Visibility.Visible;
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
