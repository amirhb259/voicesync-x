using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VoiceSyncX.Core;
using VoiceSyncX.Core.Models;
using VoiceSyncX.Core.Pipeline;

namespace VoiceSyncX.App.ViewModels;

public sealed class SubtitleItem
{
    public SubtitleItem(Subtitle s)
    {
        Text = s.Text;
        Original = s.Original;
        Meta = $"{s.Time:HH:mm:ss} · {s.SourceLanguage.ToUpperInvariant()} → {s.TargetLanguage.ToUpperInvariant()} · {s.Latency.TotalMilliseconds:0} ms";
        Time = $"{s.Time:HH:mm}";
        Route = $"{s.SourceLanguage.ToUpperInvariant()} → {s.TargetLanguage.ToUpperInvariant()}";
        Latency = $"{s.Latency.TotalMilliseconds:0} ms";
    }

    public string Time { get; }
    public string Route { get; }
    public string Latency { get; }

    public string Text { get; }
    public string Original { get; }
    public string Meta { get; }
}

public sealed partial class AppChoiceViewModel : ObservableObject
{
    private readonly Action _changed;

    public AppChoiceViewModel(string name, bool selected, string detail, Action changed)
    {
        Name = name;
        _isSelected = selected;
        _detail = detail;
        _changed = changed;
    }

    public string Name { get; }

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string _detail;

    partial void OnIsSelectedChanged(bool value) => _changed();
}

/// <summary>One downloadable model with its download state.</summary>
public sealed partial class ModelItemViewModel : ObservableObject
{
    private readonly ModelDownloader _downloader;
    private readonly Action<ModelItemViewModel> _select;
    private CancellationTokenSource? _cts;

    public ModelItemViewModel(ModelInfo info, ModelDownloader downloader, Action<ModelItemViewModel> select)
    {
        Info = info;
        _downloader = downloader;
        _select = select;
        Refresh();
    }

    public ModelInfo Info { get; }
    public string Name => Info.DisplayName;
    public string Description => Info.Description;
    public string Meta => $"{Info.SizeDisplay} · {Info.License}";

    [ObservableProperty] private bool _isInstalled;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isRecommended;

    /// <summary>Two-way bound to the card's radio button.</summary>
    public bool IsChecked
    {
        get => IsSelected;
        set
        {
            if (value && !IsSelected) _select(this);
            OnPropertyChanged();
        }
    }

    partial void OnIsSelectedChanged(bool value) => OnPropertyChanged(nameof(IsChecked));

    public void Refresh()
    {
        IsInstalled = Info.IsInstalled;
        if (!IsDownloading)
        {
            var part = Info.LocalPath + ".part";
            Status = IsInstalled ? "Installiert · Prüfsumme bestätigt"
                : File.Exists(part) ? $"Pausiert bei {new FileInfo(part).Length / (double)Info.SizeBytes:P0}"
                : "Nicht heruntergeladen";
        }
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (IsDownloading || IsInstalled) return;
        IsDownloading = true;
        _cts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<DownloadProgress>(p =>
            {
                Progress = p.Fraction;
                Status = p.Stage == "Verifying"
                    ? "SHA-256-Prüfsumme wird geprüft …"
                    : $"{p.BytesDone / 1048576.0:N0} von {p.BytesTotal / 1048576.0:N0} MB · {p.BytesPerSecond / 1048576.0:0.0} MB/s";
            });
            await _downloader.DownloadAsync(Info, progress, _cts.Token);
            Log.Info($"Model downloaded and verified: {Info.FileName}");
        }
        catch (OperationCanceledException)
        {
            Status = "Pausiert";
        }
        catch (Exception ex)
        {
            Log.Error($"Download failed: {Info.FileName}", ex);
            Status = $"Fehlgeschlagen: {UserMessages.Describe(ex)}";
        }
        finally
        {
            IsDownloading = false;
            _cts?.Dispose();
            _cts = null;
            var failedStatus = Status.StartsWith("Fehlgeschlagen", StringComparison.Ordinal) ? Status : null;
            Refresh();
            if (failedStatus is not null) Status = failedStatus;
        }
    }

    [RelayCommand]
    private void Cancel() => _cts?.Cancel();

    [RelayCommand]
    private void Delete()
    {
        if (IsDownloading) return;
        try
        {
            if (File.Exists(Info.LocalPath)) File.Delete(Info.LocalPath);
            if (File.Exists(Info.LocalPath + ".part")) File.Delete(Info.LocalPath + ".part");
        }
        catch (Exception ex)
        {
            Status = $"Löschen nicht möglich: {UserMessages.Describe(ex)}";
            return;
        }
        Refresh();
    }
}

/// <summary>A language the user understands (speech in it is not translated).</summary>
public sealed partial class LanguageChipViewModel : ObservableObject
{
    private readonly Action _changed;

    public LanguageChipViewModel(Language language, bool isChecked, Action changed)
    {
        Language = language;
        _isChecked = isChecked;
        _changed = changed;
    }

    public Language Language { get; }
    public string Name => Language.Display;

    [ObservableProperty] private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _changed();
}
