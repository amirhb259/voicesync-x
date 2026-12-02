namespace VoiceSyncX.Core;

public static class AppPaths
{
    public const string AppFolderName = "VoiceSyncX";

    /// <summary>%APPDATA%\VoiceSyncX — small roaming settings.</summary>
    public static string SettingsDirectory =>
        Override("VOICESYNCX_SETTINGS_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName);

    /// <summary>%LOCALAPPDATA%\VoiceSyncX — machine-local data that survives updates.</summary>
    public static string LocalDataDirectory =>
        Override("VOICESYNCX_DATA_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName);

    public static string ModelsDirectory => Path.Combine(LocalDataDirectory, "models");

    public static string LogsDirectory => Override("VOICESYNCX_LOG_DIR") ?? Path.Combine(LocalDataDirectory, "logs");

    public static string TranscriptsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VoiceSync X", "Transcripts");

    /// <summary>Bundled assets next to the executable (e.g. the Silero VAD model).</summary>
    public static string BundledModelsDirectory => Path.Combine(AppContext.BaseDirectory, "models");

    public static string SileroVadModelPath => Path.Combine(BundledModelsDirectory, "silero_vad.onnx");

    private static string? Override(string variable)
    {
        var v = Environment.GetEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }
}
