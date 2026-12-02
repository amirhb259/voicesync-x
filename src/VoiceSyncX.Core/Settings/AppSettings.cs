using System.Globalization;
using System.Text.Json.Serialization;

namespace VoiceSyncX.Core.Settings;

[JsonConverter(typeof(JsonStringEnumConverter<CaptureMode>))]
public enum CaptureMode
{
    /// <summary>Loopback of the default playback device (everything you hear).</summary>
    SystemAudio,
    /// <summary>Per-application loopback (Discord, browser, game...). Windows 10 2004+.</summary>
    SelectedApps,
}

[JsonConverter(typeof(JsonStringEnumConverter<ComputeBackend>))]
public enum ComputeBackend
{
    Auto,
    Vulkan,
    Cpu,
}

[JsonConverter(typeof(JsonStringEnumConverter<OverlayAnchor>))]
public enum OverlayAnchor
{
    TopLeft,
    TopCenter,
    TopRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

public sealed class OverlaySettings
{
    public OverlayAnchor Anchor { get; set; } = OverlayAnchor.TopLeft;
    public int OffsetX { get; set; } = 24;
    public int OffsetY { get; set; } = 24;
    /// <summary>Index into the monitor list; -1 = primary monitor.</summary>
    public int Monitor { get; set; } = -1;
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 22;
    public bool Bold { get; set; } = true;
    public string TextColor { get; set; } = "#FFFFFF";
    public string BackgroundColor { get; set; } = "#0E0F12";
    public double BackgroundOpacity { get; set; } = 0.62;
    public double TextOpacity { get; set; } = 1.0;
    public int MaxLines { get; set; } = 2;
    public double MaxWidth { get; set; } = 760;
    public double HideAfterSeconds { get; set; } = 7;
    public bool ShowOriginal { get; set; } = false;
    public bool ShowLanguageTag { get; set; } = true;
    public bool HideFromScreenCapture { get; set; } = false;

    public OverlaySettings Clone() => (OverlaySettings)MemberwiseClone();
}

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;

    // Activation
    public string Hotkey { get; set; } = "Ctrl+Alt+T";
    public bool StartMinimized { get; set; } = false;

    // Audio
    public CaptureMode CaptureMode { get; set; } = CaptureMode.SystemAudio;
    /// <summary>Process names (without .exe) captured in <see cref="CaptureMode.SelectedApps"/> mode.</summary>
    public List<string> SelectedApps { get; set; } = new() { "Discord" };
    /// <summary>Playback endpoint id for system audio; null = follow Windows default.</summary>
    public string? OutputDeviceId { get; set; }
    public bool HideOnMicSpeech { get; set; } = true;
    /// <summary>Capture endpoint id; null = Windows default microphone.</summary>
    public string? MicrophoneDeviceId { get; set; }
    public double MicSpeechThreshold { get; set; } = 0.6;

    // Speech detection
    public double VadThreshold { get; set; } = 0.5;
    public int EndOfSpeechSilenceMs { get; set; } = 450;
    public int MaxSegmentMs { get; set; } = 9000;
    public int MinSpeechMs { get; set; } = 250;

    // Recognition
    public string SpeechModelId { get; set; } = "whisper-large-v3-turbo-q8";
    public ComputeBackend Backend { get; set; } = ComputeBackend.Auto;
    public int GpuDevice { get; set; } = 0;
    /// <summary>"auto" or an ISO-639-1 code to force the spoken language.</summary>
    public string SpokenLanguage { get; set; } = "auto";

    // Translation
    public string TranslationModelId { get; set; } = "";
    public string TargetLanguage { get; set; } = DefaultTargetLanguage();
    /// <summary>Speech already in one of these languages is not shown (besides the target language).</summary>
    public List<string> IgnoredLanguages { get; set; } = new();
    public bool KeepModelsLoaded { get; set; } = true;

    public OverlaySettings Overlay { get; set; } = new();

    // Privacy / updates
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>Off by default: no conversation is ever written to disk unless the user enables this.</summary>
    public bool SaveTranscripts { get; set; } = false;
    public DateTimeOffset? LastUpdateCheck { get; set; }
    public string? SkippedVersion { get; set; }

    public static string DefaultTargetLanguage()
    {
        var code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return Languages.IsTranslationTarget(code) ? code : "en";
    }
}
