using System.Collections.Concurrent;
using System.Text;

namespace VoiceSyncX.Core;

/// <summary>
/// Minimal local diagnostic log (%LOCALAPPDATA%\VoiceSyncX\logs). Never contains recognized or
/// translated speech — only technical events — and it never leaves the machine.
/// </summary>
public static class Log
{
    private static readonly BlockingCollection<string> Queue = new(new ConcurrentQueue<string>(), 4096);
    private static readonly object InitGate = new();
    private static Thread? _writer;
    private static string? _file;

    public static event Action<string>? MessageLogged;

    public static string? CurrentFile => _file;

    public static void Info(string message) => Write("INF", message);
    public static void Warn(string message) => Write("WRN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
        System.Diagnostics.Debug.WriteLine(line);
        MessageLogged?.Invoke(line);
        EnsureWriter();
        Queue.TryAdd(line);
    }

    private static void EnsureWriter()
    {
        if (_writer is not null) return;
        lock (InitGate)
        {
            if (_writer is not null) return;
            try
            {
                Directory.CreateDirectory(AppPaths.LogsDirectory);
                _file = Path.Combine(AppPaths.LogsDirectory, $"voicesyncx-{DateTime.Now:yyyyMMdd}.log");
                PruneOldLogs();
            }
            catch
            {
                _file = null;
            }

            _writer = new Thread(WriterLoop) { IsBackground = true, Name = "VoiceSyncX log writer" };
            _writer.Start();
        }
    }

    private static void WriterLoop()
    {
        foreach (var line in Queue.GetConsumingEnumerable())
        {
            if (_file is null) continue;
            try { File.AppendAllText(_file, line + Environment.NewLine, Encoding.UTF8); }
            catch { /* disk full or locked: logging must never crash the app */ }
        }
    }

    private static void PruneOldLogs()
    {
        foreach (var f in Directory.EnumerateFiles(AppPaths.LogsDirectory, "voicesyncx-*.log"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-7)) File.Delete(f);
            }
            catch { /* ignore */ }
        }
    }
}
