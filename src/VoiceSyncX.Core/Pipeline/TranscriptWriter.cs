namespace VoiceSyncX.Core.Pipeline;

/// <summary>
/// Optional, opt-in transcript file (Settings → Privacy). Disabled by default; when disabled nothing
/// recognised or translated is ever written to disk.
/// </summary>
public static class TranscriptWriter
{
    private static readonly object Gate = new();

    public static void Append(Subtitle s)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.TranscriptsDirectory);
                var file = Path.Combine(AppPaths.TranscriptsDirectory, $"{s.Time:yyyy-MM-dd}.txt");
                File.AppendAllText(file, $"[{s.Time:HH:mm:ss}] ({s.SourceLanguage}→{s.TargetLanguage}) {s.Original}{Environment.NewLine}           → {s.Text}{Environment.NewLine}");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Transcript write failed: {ex.Message}");
        }
    }
}
