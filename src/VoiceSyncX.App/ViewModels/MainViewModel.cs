using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NAudio.CoreAudioApi;
using VoiceSyncX.App.Services;
using VoiceSyncX.Core;
using VoiceSyncX.Core.Audio;
using VoiceSyncX.Core.Hardware;
using VoiceSyncX.Core.Models;
using VoiceSyncX.Core.Pipeline;
using VoiceSyncX.Core.Settings;
using VoiceSyncX.Update;

namespace VoiceSyncX.App.ViewModels;

public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class MainViewModel : ObservableObject
{
    private static readonly Language AutoDetect = new("auto", "Auto-detect", "Automatisch erkennen");
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private readonly SettingsStore _store;
    private readonly TranslationPipeline _pipeline;
    private readonly UpdateService _updates;
    private readonly AutostartService _autostart;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _restartTimer;
    private readonly ModelDownloader _downloader = new();
    private bool _loading = true;

    public MainViewModel(SettingsStore store, AppSettings settings, TranslationPipeline pipeline, UpdateService updates, Dispatcher dispatcher)
    {
        _store = store;
        Settings = settings;
        _pipeline = pipeline;
        _updates = updates;
        _autostart = new AutostartService(updates.Layout);
        _saveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background, (_, _) => FlushSave(), dispatcher);
        _restartTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Background, async (_, _) => await RestartIfActiveAsync(), dispatcher);

        var gpu = GpuInfo.Primary();
        bool vulkan = GpuInfo.IsVulkanAvailable();
        GpuText = gpu is null
            ? "Keine dedizierte Grafikkarte gefunden – Berechnung auf der CPU."
            : $"{gpu.Name} · {gpu.DedicatedGiB.ToString("0.#", De)} GB · {(vulkan ? "Vulkan verfügbar" : "Vulkan-Treiber fehlt")}";
        bool gpuUsable = gpu is not null && vulkan && settings.Backend != ComputeBackend.Cpu;
        var recommendedMt = ModelCatalog.RecommendedTranslation(gpu?.DedicatedGiB ?? 0, gpuUsable);
        var recommendedAsr = ModelCatalog.RecommendedSpeech(gpuUsable);
        if (ModelCatalog.Find(settings.TranslationModelId) is null) settings.TranslationModelId = recommendedMt.Id;
        if (ModelCatalog.Find(settings.SpeechModelId) is null) settings.SpeechModelId = recommendedAsr.Id;

        SpeechModels = new(ModelCatalog.OfKind(ModelKind.Speech).Select(m => new ModelItemViewModel(m, _downloader, SelectModel) { IsSelected = m.Id == settings.SpeechModelId, IsRecommended = m.Id == recommendedAsr.Id }));
        TranslationModels = new(ModelCatalog.OfKind(ModelKind.Translation).Select(m => new ModelItemViewModel(m, _downloader, SelectModel) { IsSelected = m.Id == settings.TranslationModelId, IsRecommended = m.Id == recommendedMt.Id }));
        foreach (var m in SpeechModels.Concat(TranslationModels))
        {
            m.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(ModelItemViewModel.IsInstalled) or nameof(ModelItemViewModel.IsDownloading))
                {
                    OnPropertyChanged(nameof(ModelsReady));
                    OnPropertyChanged(nameof(ModelsHint));
                }
            };
        }

        TargetLanguages = Languages.TranslationTargets.OrderBy(l => l.Display, StringComparer.Create(De, true)).ToList();
        SpokenOptions = new[] { AutoDetect }.Concat(Languages.SpokenLanguages).ToList();
        FontFamilies = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n, StringComparer.Create(De, true)).ToList();
        RefreshDevices();
        RefreshApps();
        RefreshMonitors();
        RebuildUnderstoodLanguages();

        Recent.CollectionChanged += (_, _) => OnPropertyChanged(nameof(RecentCountText));
        _pipeline.StateChanged += (state, text) => dispatcher.BeginInvoke(() => OnPipelineState(state, text));
        _pipeline.Notice += msg => dispatcher.BeginInvoke(() => ShowBanner(msg, warning: true));
        _pipeline.SpeechLevel += level => dispatcher.BeginInvoke(() => SpeechLevel = level);

        VersionText = $"Version {updates.CurrentVersion.ToString(3)}{(updates.IsInstalled ? "" : " · portable Ausführung")}";
        _loading = false;
    }

    public AppSettings Settings { get; }
    public OverlaySettings Overlay => Settings.Overlay;

    public event Action? OverlaySettingsChanged;
    public event Action<bool>? EditPositionRequested;
    public event Action? PreviewRequested;
    public event Action<UpdateManifest>? UpdateAvailable;
    public event Action<string>? HotkeyChangeRequested;

    // ---------- Activation ----------
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Bereit";
    [ObservableProperty] private string _stateKind = "idle"; // idle | loading | active | error
    [ObservableProperty] private string _runtimeText = "";
    [ObservableProperty] private string _latencyText = "";
    [ObservableProperty] private string _recognitionMetric = "–";
    [ObservableProperty] private string _translationMetric = "–";
    [ObservableProperty] private string _runtimeMetric = "–";
    [ObservableProperty] private string? _banner;
    [ObservableProperty] private bool _bannerIsWarning;
    [ObservableProperty] private double _speechLevel;
    [ObservableProperty] private int _selectedTab;
    [ObservableProperty] private string _hotkeyStatus = "";

    public string ToggleLabel => IsActive ? "Übersetzung beenden" : IsBusy ? "Modelle werden geladen …" : "Übersetzung starten";
    public ObservableCollection<SubtitleItem> Recent { get; } = new();

    public string RecentCountText => Recent.Count == 1 ? "1 Eintrag · nur bis zum Beenden" : $"{Recent.Count} Einträge · nur bis zum Beenden";

    partial void OnIsActiveChanged(bool value) => OnPropertyChanged(nameof(ToggleLabel));
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(ToggleLabel));

    public bool ModelsReady => ModelCatalog.Find(Settings.SpeechModelId)?.IsInstalled == true && ModelCatalog.Find(Settings.TranslationModelId)?.IsInstalled == true;

    public string ModelsHint
    {
        get
        {
            var missing = new[] { ModelCatalog.Find(Settings.SpeechModelId), ModelCatalog.Find(Settings.TranslationModelId) }
                .Where(m => m is not null && !m.IsInstalled).Select(m => m!).ToList();
            if (missing.Count == 0) return "";
            long bytes = missing.Sum(m => m.SizeBytes);
            return $"Bitte zuerst die ausgewählten Modelle herunterladen ({(bytes / (double)(1L << 30)).ToString("0.0", De)} GB, einmalig).";
        }
    }

    [RelayCommand]
    public async Task ToggleAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            if (IsActive)
            {
                await _pipeline.StopAsync();
                return;
            }
            if (!ModelsReady)
            {
                SelectedTab = 3;
                ShowBanner(ModelsHint, warning: true);
                return;
            }
            Banner = null;
            FlushSave();
            await _pipeline.StartAsync(Settings);
        }
        catch (Exception ex)
        {
            ShowBanner(UserMessages.Describe(ex), warning: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnPipelineState(PipelineState state, string text)
    {
        IsActive = state == PipelineState.Listening;
        StatusText = text;
        StateKind = state switch
        {
            PipelineState.Listening => "active",
            PipelineState.Loading => "loading",
            PipelineState.Error => "error",
            _ => "idle",
        };
        if (state == PipelineState.Listening)
        {
            RuntimeText = $"Spracherkennung: {Describe(_pipeline.SpeechRuntime)} · Übersetzung: {Describe(_pipeline.TranslationRuntime)}";
            RuntimeMetric = Short(_pipeline.SpeechRuntime) == Short(_pipeline.TranslationRuntime)
                ? Short(_pipeline.SpeechRuntime)
                : $"{Short(_pipeline.SpeechRuntime)} / {Short(_pipeline.TranslationRuntime)}";
        }
        if (state == PipelineState.Stopped)
        {
            Recent.Clear(); // the session history only exists while translating
            LatencyText = "";
            RuntimeText = "";
            RecognitionMetric = TranslationMetric = RuntimeMetric = "–";
            SpeechLevel = 0;
        }
    }

    private static string Short(string? runtime) =>
        runtime is null ? "–"
        : runtime.Contains("Vulkan", StringComparison.OrdinalIgnoreCase) ? "GPU"
        : runtime.Contains("Cpu", StringComparison.OrdinalIgnoreCase) ? "CPU"
        : runtime;

    private static string Describe(string? runtime) =>
        runtime is null ? "–"
        : runtime.Contains("Vulkan", StringComparison.OrdinalIgnoreCase) ? "Grafikkarte (Vulkan)"
        : runtime.Contains("Cpu", StringComparison.OrdinalIgnoreCase) ? "Prozessor (CPU)"
        : runtime;

    public void OnSubtitle(Subtitle s)
    {
        Recent.Insert(0, new SubtitleItem(s));
        while (Recent.Count > 30) Recent.RemoveAt(Recent.Count - 1);
        LatencyText = $"Zuletzt: Erkennung {s.RecognitionTime.TotalMilliseconds:0} ms · Übersetzung {s.TranslationTime.TotalMilliseconds:0} ms";
        RecognitionMetric = $"{s.RecognitionTime.TotalMilliseconds:0} ms";
        TranslationMetric = $"{s.TranslationTime.TotalMilliseconds:0} ms";
    }

    public void ShowBanner(string message, bool warning)
    {
        Banner = message;
        BannerIsWarning = warning;
    }

    [RelayCommand]
    private void DismissBanner() => Banner = null;

    // ---------- Languages ----------
    public IReadOnlyList<Language> TargetLanguages { get; }
    public IReadOnlyList<Language> SpokenOptions { get; }

    public Language? SelectedTargetLanguage
    {
        get => TargetLanguages.FirstOrDefault(l => l.Code == Settings.TargetLanguage);
        set
        {
            if (value is null) return;
            Update(() => Settings.TargetLanguage = value.Code, live: true);
            RebuildUnderstoodLanguages();
        }
    }

    public Language? SelectedSpokenLanguage
    {
        get => SpokenOptions.FirstOrDefault(l => l.Code == Settings.SpokenLanguage) ?? AutoDetect;
        set { if (value is not null) Update(() => Settings.SpokenLanguage = value.Code, live: true); }
    }

    /// <summary>Languages the user understands besides the target language: shown untranslated → hidden.</summary>
    public ObservableCollection<LanguageChipViewModel> UnderstoodLanguages { get; } = new();

    private void RebuildUnderstoodLanguages()
    {
        UnderstoodLanguages.Clear();
        foreach (var l in TargetLanguages.Where(l => l.Code != Settings.TargetLanguage))
            UnderstoodLanguages.Add(new LanguageChipViewModel(l, Settings.IgnoredLanguages.Contains(l.Code), OnUnderstoodChanged));
    }

    private void OnUnderstoodChanged()
    {
        Update(() => Settings.IgnoredLanguages = UnderstoodLanguages.Where(c => c.IsChecked).Select(c => c.Language.Code).ToList(), live: true, property: null);
    }

    // ---------- Hotkey ----------
    public string Hotkey
    {
        get => Settings.Hotkey;
        set
        {
            if (!HotkeyGesture.TryParse(value, out var g)) return;
            Update(() => Settings.Hotkey = g.ToString());
            HotkeyChangeRequested?.Invoke(Settings.Hotkey);
        }
    }

    /// <summary>Hotkey split into keys for keycap display ("Strg", "Umschalt", "X").</summary>
    public IReadOnlyList<string> HotkeyKeys => HotkeyDisplay.Split(" + ", StringSplitOptions.RemoveEmptyEntries);

    public string HotkeyDisplay => HotkeyGesture.TryParse(Settings.Hotkey, out var g) ? g.ToGermanString() : Settings.Hotkey;

    partial void OnHotkeyStatusChanged(string value)
    {
        OnPropertyChanged(nameof(HotkeyDisplay));
        OnPropertyChanged(nameof(HotkeyKeys));
    }

    // ---------- Audio ----------
    public bool CaptureSystemAudio
    {
        get => Settings.CaptureMode == CaptureMode.SystemAudio;
        set { if (value) Update(() => Settings.CaptureMode = CaptureMode.SystemAudio, restart: true, also: nameof(CaptureSelectedApps)); }
    }

    public bool CaptureSelectedApps
    {
        get => Settings.CaptureMode == CaptureMode.SelectedApps;
        set { if (value) Update(() => Settings.CaptureMode = CaptureMode.SelectedApps, restart: true, also: nameof(CaptureSystemAudio)); }
    }

    public ObservableCollection<AppChoiceViewModel> AppChoices { get; } = new();

    [RelayCommand]
    public void RefreshApps()
    {
        IReadOnlyList<AudioAppInfo> running;
        try { running = AudioDevices.GetAudioApps(); }
        catch (Exception ex) { Log.Warn($"App list failed: {ex.Message}"); running = Array.Empty<AudioAppInfo>(); }

        var names = new List<string>();
        foreach (var n in Settings.SelectedApps.Concat(running.Select(r => r.ProcessName)).Concat(AudioDevices.SuggestedApps))
            if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);

        bool wasLoading = _loading;
        _loading = true;
        AppChoices.Clear();
        foreach (var name in names)
        {
            var r = running.Where(a => a.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            string detail = r.Count == 0 ? "nicht gestartet" : r.Any(a => a.IsActive) ? "spielt Ton ab" : "läuft";
            bool selected = Settings.SelectedApps.Contains(name, StringComparer.OrdinalIgnoreCase);
            AppChoices.Add(new AppChoiceViewModel(name, selected, detail, OnAppSelectionChanged));
        }
        _loading = wasLoading;
    }

    private void OnAppSelectionChanged()
    {
        if (_loading) return;
        Settings.SelectedApps = AppChoices.Where(a => a.IsSelected).Select(a => a.Name).ToList();
        SaveSoon();
        _pipeline.UpdateLiveSettings(Settings); // the app scanner picks selections up live
    }

    public ObservableCollection<Choice<string?>> OutputDevices { get; } = new();
    public ObservableCollection<Choice<string?>> Microphones { get; } = new();

    [RelayCommand]
    public void RefreshDevices()
    {
        OutputDevices.Clear();
        Microphones.Clear();
        OutputDevices.Add(new Choice<string?>(null, "Windows-Standardausgabe"));
        Microphones.Add(new Choice<string?>(null, "Windows-Standardmikrofon"));
        try
        {
            foreach (var d in AudioDevices.GetDevices(DataFlow.Render)) OutputDevices.Add(new Choice<string?>(d.Id, d.Name));
            foreach (var d in AudioDevices.GetDevices(DataFlow.Capture)) Microphones.Add(new Choice<string?>(d.Id, d.Name));
        }
        catch (Exception ex)
        {
            Log.Warn($"Device enumeration failed: {ex.Message}");
        }
        OnPropertyChanged(nameof(SelectedOutputDevice));
        OnPropertyChanged(nameof(SelectedMicrophone));
    }

    public Choice<string?>? SelectedOutputDevice
    {
        get => OutputDevices.FirstOrDefault(d => d.Value == Settings.OutputDeviceId) ?? OutputDevices.FirstOrDefault();
        set { if (value is not null && value.Value != Settings.OutputDeviceId) Update(() => Settings.OutputDeviceId = value.Value, restart: true); }
    }

    public Choice<string?>? SelectedMicrophone
    {
        get => Microphones.FirstOrDefault(d => d.Value == Settings.MicrophoneDeviceId) ?? Microphones.FirstOrDefault();
        set { if (value is not null && value.Value != Settings.MicrophoneDeviceId) Update(() => Settings.MicrophoneDeviceId = value.Value, restart: true); }
    }

    public bool HideOnMicSpeech
    {
        get => Settings.HideOnMicSpeech;
        set => Update(() => Settings.HideOnMicSpeech = value, restart: true, overlay: true);
    }

    public double VadThreshold
    {
        get => Settings.VadThreshold;
        set => Update(() => Settings.VadThreshold = Math.Round(value, 2), restart: true);
    }

    public double EndOfSpeechSilenceMs
    {
        get => Settings.EndOfSpeechSilenceMs;
        set => Update(() => Settings.EndOfSpeechSilenceMs = (int)Math.Round(value / 50) * 50, restart: true);
    }

    public double MaxSegmentSeconds
    {
        get => Settings.MaxSegmentMs / 1000.0;
        set => Update(() => Settings.MaxSegmentMs = (int)Math.Round(value) * 1000, restart: true);
    }

    // ---------- Overlay ----------
    public IReadOnlyList<Choice<OverlayAnchor>> Anchors { get; } = new[]
    {
        new Choice<OverlayAnchor>(OverlayAnchor.TopLeft, "Oben links"),
        new Choice<OverlayAnchor>(OverlayAnchor.TopCenter, "Oben mittig"),
        new Choice<OverlayAnchor>(OverlayAnchor.TopRight, "Oben rechts"),
        new Choice<OverlayAnchor>(OverlayAnchor.BottomLeft, "Unten links"),
        new Choice<OverlayAnchor>(OverlayAnchor.BottomCenter, "Unten mittig"),
        new Choice<OverlayAnchor>(OverlayAnchor.BottomRight, "Unten rechts"),
    };

    public Choice<OverlayAnchor>? SelectedAnchor
    {
        get => Anchors.FirstOrDefault(a => a.Value == Overlay.Anchor);
        set
        {
            if (value is null || value.Value == Overlay.Anchor) return;
            Update(() =>
            {
                Overlay.Anchor = value.Value;
                bool centered = value.Value is OverlayAnchor.TopCenter or OverlayAnchor.BottomCenter;
                Overlay.OffsetX = centered ? 0 : 24;
                Overlay.OffsetY = value.Value is OverlayAnchor.BottomCenter ? 96 : 24;
            }, overlay: true);
        }
    }

    public ObservableCollection<Choice<int>> Monitors { get; } = new();

    [RelayCommand]
    public void RefreshMonitors()
    {
        Monitors.Clear();
        Monitors.Add(new Choice<int>(-1, "Hauptbildschirm"));
        var screens = System.Windows.Forms.Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
            Monitors.Add(new Choice<int>(i, $"Bildschirm {i + 1} · {screens[i].Bounds.Width} × {screens[i].Bounds.Height}{(screens[i].Primary ? " (Haupt)" : "")}"));
        OnPropertyChanged(nameof(SelectedMonitor));
    }

    public Choice<int>? SelectedMonitor
    {
        get => Monitors.FirstOrDefault(m => m.Value == Overlay.Monitor) ?? Monitors.FirstOrDefault();
        set { if (value is not null && value.Value != Overlay.Monitor) Update(() => Overlay.Monitor = value.Value, overlay: true); }
    }

    public IReadOnlyList<string> FontFamilies { get; }

    public string SelectedFont
    {
        get => Overlay.FontFamily;
        set => Update(() => Overlay.FontFamily = value, overlay: true);
    }

    public double FontSize { get => Overlay.FontSize; set => Update(() => Overlay.FontSize = Math.Round(value), overlay: true); }
    public bool Bold { get => Overlay.Bold; set => Update(() => Overlay.Bold = value, overlay: true); }
    public double BackgroundOpacity { get => Overlay.BackgroundOpacity; set => Update(() => Overlay.BackgroundOpacity = Math.Round(value, 2), overlay: true); }
    public double TextOpacity { get => Overlay.TextOpacity; set => Update(() => Overlay.TextOpacity = Math.Round(value, 2), overlay: true); }
    public double MaxLines { get => Overlay.MaxLines; set => Update(() => Overlay.MaxLines = (int)Math.Round(value), overlay: true); }
    public double HideAfterSeconds { get => Overlay.HideAfterSeconds; set => Update(() => Overlay.HideAfterSeconds = Math.Round(value), overlay: true); }
    public double MaxWidth { get => Overlay.MaxWidth; set => Update(() => Overlay.MaxWidth = Math.Round(value / 10) * 10, overlay: true); }
    public bool ShowOriginal { get => Overlay.ShowOriginal; set => Update(() => Overlay.ShowOriginal = value, overlay: true); }
    public bool ShowLanguageTag { get => Overlay.ShowLanguageTag; set => Update(() => Overlay.ShowLanguageTag = value, overlay: true); }
    public bool HideFromScreenCapture { get => Overlay.HideFromScreenCapture; set => Update(() => Overlay.HideFromScreenCapture = value, overlay: true); }

    public IReadOnlyList<string> TextSwatches { get; } = new[] { "#FFFFFF", "#F2E3A4", "#C2E1FF", "#CBEFD4", "#FFD3C7", "#D9DAE0" };
    public IReadOnlyList<string> BackgroundSwatches { get; } = new[] { "#0E0F12", "#1B1D24", "#101A2C", "#1B1510", "#000000", "#2A2C33" };

    public string TextColor
    {
        get => Overlay.TextColor;
        set { if (IsColor(value)) Update(() => Overlay.TextColor = value.Trim(), overlay: true); }
    }

    public string BackgroundColor
    {
        get => Overlay.BackgroundColor;
        set { if (IsColor(value)) Update(() => Overlay.BackgroundColor = value.Trim(), overlay: true); }
    }

    [RelayCommand] private void SetTextColor(string c) => TextColor = c;
    [RelayCommand] private void SetBackgroundColor(string c) => BackgroundColor = c;

    [ObservableProperty] private bool _isEditingPosition;

    public string EditPositionLabel => IsEditingPosition ? "Fertig" : "Verschieben …";

    partial void OnIsEditingPositionChanged(bool value) => OnPropertyChanged(nameof(EditPositionLabel));

    [RelayCommand]
    private void ToggleEditPosition()
    {
        IsEditingPosition = !IsEditingPosition;
        EditPositionRequested?.Invoke(IsEditingPosition);
    }

    [RelayCommand]
    private void Preview() => PreviewRequested?.Invoke();

    [RelayCommand]
    private void ResetOverlay()
    {
        Settings.Overlay = new OverlaySettings();
        foreach (var p in new[] { nameof(SelectedAnchor), nameof(SelectedMonitor), nameof(SelectedFont), nameof(FontSize), nameof(Bold), nameof(BackgroundOpacity), nameof(TextOpacity), nameof(MaxLines), nameof(HideAfterSeconds), nameof(MaxWidth), nameof(ShowOriginal), nameof(ShowLanguageTag), nameof(HideFromScreenCapture), nameof(TextColor), nameof(BackgroundColor), nameof(Overlay) })
            OnPropertyChanged(p);
        SaveSoon();
        OverlaySettingsChanged?.Invoke();
    }

    public void ApplyDraggedPosition(OverlayAnchor anchor, int x, int y, int monitor)
    {
        Overlay.Anchor = anchor;
        Overlay.OffsetX = x;
        Overlay.OffsetY = y;
        Overlay.Monitor = monitor;
        OnPropertyChanged(nameof(SelectedAnchor));
        OnPropertyChanged(nameof(SelectedMonitor));
        SaveSoon();
    }

    // ---------- Models ----------
    public ObservableCollection<ModelItemViewModel> SpeechModels { get; }
    public ObservableCollection<ModelItemViewModel> TranslationModels { get; }
    public string GpuText { get; }

    public IReadOnlyList<Choice<ComputeBackend>> Backends { get; } = new[]
    {
        new Choice<ComputeBackend>(ComputeBackend.Auto, "Automatisch (Grafikkarte, falls vorhanden)"),
        new Choice<ComputeBackend>(ComputeBackend.Vulkan, "Grafikkarte · Vulkan (AMD, NVIDIA, Intel)"),
        new Choice<ComputeBackend>(ComputeBackend.Cpu, "Nur Prozessor (CPU)"),
    };

    public Choice<ComputeBackend>? SelectedBackend
    {
        get => Backends.FirstOrDefault(b => b.Value == Settings.Backend);
        set
        {
            if (value is null || value.Value == Settings.Backend) return;
            Update(() => Settings.Backend = value.Value);
            ShowBanner("Die Änderung der Recheneinheit wird nach einem Neustart von VoiceSync X wirksam.", warning: false);
        }
    }

    public bool KeepModelsLoaded { get => Settings.KeepModelsLoaded; set => Update(() => Settings.KeepModelsLoaded = value); }

    private void SelectModel(ModelItemViewModel item)
    {
        var list = item.Info.Kind == ModelKind.Speech ? SpeechModels : TranslationModels;
        foreach (var m in list) m.IsSelected = ReferenceEquals(m, item);
        Update(() =>
        {
            if (item.Info.Kind == ModelKind.Speech) Settings.SpeechModelId = item.Info.Id;
            else Settings.TranslationModelId = item.Info.Id;
        }, restart: true, property: null);
        OnPropertyChanged(nameof(ModelsReady));
        OnPropertyChanged(nameof(ModelsHint));
    }

    [RelayCommand]
    private async Task DownloadSelectedAsync()
    {
        var tasks = SpeechModels.Concat(TranslationModels).Where(m => m.IsSelected && !m.IsInstalled && !m.IsDownloading)
            .Select(m => m.DownloadCommand.ExecuteAsync(null));
        await Task.WhenAll(tasks);
        OnPropertyChanged(nameof(ModelsReady));
        OnPropertyChanged(nameof(ModelsHint));
    }

    [RelayCommand]
    private void OpenModelsFolder() => OpenFolder(AppPaths.ModelsDirectory);

    // ---------- Updates ----------
    public string VersionText { get; }
    [ObservableProperty] private string _updateStatus = "Noch nicht geprüft.";
    [ObservableProperty] private bool _isCheckingUpdates;

    public bool AutoCheckUpdates { get => Settings.CheckForUpdates; set => Update(() => Settings.CheckForUpdates = value); }
    public bool CanRollback => _updates.CanRollback;
    public string RollbackLabel => _updates.PreviousVersion is { } v ? $"Zurück zu Version {v}" : "Vorherige Version";

    [RelayCommand]
    public async Task CheckForUpdatesAsync() => await CheckForUpdatesCoreAsync(userInitiated: true);

    public async Task CheckForUpdatesCoreAsync(bool userInitiated)
    {
        if (IsCheckingUpdates) return;
        IsCheckingUpdates = true;
        UpdateStatus = "Suche nach Updates …";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var result = await _updates.CheckAsync(cts.Token);
            Settings.LastUpdateCheck = DateTimeOffset.Now;
            SaveSoon();
            if (result.IsNewer && !_updates.IsBadVersion(result.Manifest.Version) && (userInitiated || Settings.SkippedVersion != result.Manifest.Version))
            {
                UpdateStatus = $"Version {result.Manifest.Version} ist verfügbar (Signatur geprüft).";
                UpdateAvailable?.Invoke(result.Manifest);
            }
            else
            {
                UpdateStatus = $"VoiceSync X ist aktuell · geprüft um {DateTime.Now:HH:mm} Uhr";
            }
        }
        catch (Exception ex)
        {
            UpdateStatus = ex is UpdateVerificationException
                ? $"Update abgelehnt: {ex.Message}"
                : $"Prüfung fehlgeschlagen: {UserMessages.Describe(ex)}";
            Log.Warn($"Update check: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    public void SkipVersion(string version) => Update(() => Settings.SkippedVersion = version, property: null);

    [RelayCommand]
    private async Task RollbackAsync()
    {
        try { await _updates.RollbackAndRestartAsync(); }
        catch (Exception ex) { ShowBanner(UserMessages.Describe(ex), warning: true); }
    }

    // ---------- General / privacy ----------
    public bool AutostartAvailable => _autostart.IsAvailable;

    public bool StartWithWindows
    {
        get => _autostart.IsEnabled;
        set
        {
            if (!_autostart.TrySet(value)) ShowBanner("Der Autostart konnte nicht geändert werden.", warning: true);
            OnPropertyChanged();
        }
    }

    public bool SaveTranscripts { get => Settings.SaveTranscripts; set => Update(() => Settings.SaveTranscripts = value, live: true); }
    public bool StartMinimized { get => Settings.StartMinimized; set => Update(() => Settings.StartMinimized = value); }

    [RelayCommand]
    private void OpenTranscripts() => OpenFolder(AppPaths.TranscriptsDirectory);

    [RelayCommand]
    private void OpenLogs() => OpenFolder(AppPaths.LogsDirectory);

    [RelayCommand]
    private void OpenUrl(string url)
    {
        // Only our own fixed links are opened (never URLs from untrusted content).
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
            Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });
    }

    // ---------- Plumbing ----------
    private void Update(Action apply, bool restart = false, bool overlay = false, bool live = false, string? also = null, [CallerMemberName] string? property = null)
    {
        apply();
        if (property is not null) OnPropertyChanged(property);
        if (also is not null) OnPropertyChanged(also);
        if (_loading) return;
        SaveSoon();
        if (overlay) OverlaySettingsChanged?.Invoke();
        if (live || restart) _pipeline.UpdateLiveSettings(Settings);
        if (restart && IsActive)
        {
            _restartTimer.Stop();
            _restartTimer.Start();
        }
    }

    private async Task RestartIfActiveAsync()
    {
        _restartTimer.Stop();
        if (!IsActive) return;
        if (IsBusy)
        {
            _restartTimer.Start(); // try again once the current start/stop has finished
            return;
        }
        IsBusy = true;
        try
        {
            FlushSave();
            await _pipeline.RestartAsync(Settings);
        }
        catch (Exception ex)
        {
            ShowBanner(UserMessages.Describe(ex), warning: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SaveSoon()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void FlushSave()
    {
        _saveTimer.Stop();
        try { _store.Save(Settings); }
        catch (Exception ex) { Log.Warn($"Saving settings failed: {ex.Message}"); }
    }

    private static bool IsColor(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        try { ColorConverter.ConvertFromString(s.Trim()); return true; }
        catch { return false; }
    }
}
