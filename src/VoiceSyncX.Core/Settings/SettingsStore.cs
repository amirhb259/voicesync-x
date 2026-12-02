using System.Text.Json;

namespace VoiceSyncX.Core.Settings;

/// <summary>Loads and atomically saves <see cref="AppSettings"/> as JSON.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly object _gate = new();

    public SettingsStore(string filePath) => FilePath = filePath;

    public string FilePath { get; }

    public static SettingsStore Default() => new(Path.Combine(AppPaths.SettingsDirectory, "settings.json"));

    public AppSettings Load()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json, Options);
                    if (settings is not null)
                    {
                        Normalize(settings);
                        return settings;
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Corrupt settings: keep a copy for inspection and fall back to defaults.
                Log.Warn($"Settings unreadable, using defaults: {ex.Message}");
                TryBackupCorrupt();
            }

            var fresh = new AppSettings();
            Normalize(fresh);
            return fresh;
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
            File.Move(tmp, FilePath, overwrite: true);
        }
    }

    internal static void Normalize(AppSettings s)
    {
        s.SelectedApps ??= new();
        s.IgnoredLanguages ??= new();
        s.Overlay ??= new();
        s.Overlay.FontSize = Math.Clamp(s.Overlay.FontSize, 10, 72);
        s.Overlay.BackgroundOpacity = Math.Clamp(s.Overlay.BackgroundOpacity, 0, 1);
        s.Overlay.TextOpacity = Math.Clamp(s.Overlay.TextOpacity, 0.2, 1);
        s.Overlay.MaxLines = Math.Clamp(s.Overlay.MaxLines, 1, 6);
        s.Overlay.HideAfterSeconds = Math.Clamp(s.Overlay.HideAfterSeconds, 1, 60);
        s.Overlay.MaxWidth = Math.Clamp(s.Overlay.MaxWidth, 240, 3000);
        s.VadThreshold = Math.Clamp(s.VadThreshold, 0.2, 0.95);
        s.MicSpeechThreshold = Math.Clamp(s.MicSpeechThreshold, 0.2, 0.95);
        s.EndOfSpeechSilenceMs = Math.Clamp(s.EndOfSpeechSilenceMs, 150, 2000);
        s.MaxSegmentMs = Math.Clamp(s.MaxSegmentMs, 2000, 28000);
        s.MinSpeechMs = Math.Clamp(s.MinSpeechMs, 64, 2000);
        if (!Languages.IsTranslationTarget(s.TargetLanguage)) s.TargetLanguage = AppSettings.DefaultTargetLanguage();
        if (string.IsNullOrWhiteSpace(s.SpokenLanguage)) s.SpokenLanguage = "auto";
        if (string.IsNullOrWhiteSpace(s.Hotkey)) s.Hotkey = "Ctrl+Alt+T";
    }

    private void TryBackupCorrupt()
    {
        try { File.Copy(FilePath, FilePath + ".corrupt", overwrite: true); } catch { /* best effort */ }
    }
}
