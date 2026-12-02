using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;

namespace VoiceSyncX.Core;

/// <summary>Turns exceptions into short German messages for the UI (technical details go to the log).</summary>
public static class UserMessages
{
    public static string Describe(Exception ex)
    {
        var e = ex is AggregateException agg && agg.InnerExceptions.Count == 1 ? agg.InnerExceptions[0] : ex;
        return e switch
        {
            OperationCanceledException => "Abgebrochen.",
            HttpRequestException { StatusCode: { } code } => $"Der Server antwortete mit Fehler {(int)code}.",
            HttpRequestException { InnerException: AuthenticationException } => "Die sichere Verbindung (TLS) konnte nicht überprüft werden.",
            HttpRequestException { InnerException: SocketException } or HttpRequestException => "Keine Verbindung zum Server. Bitte Internetverbindung prüfen.",
            TimeoutException => "Zeitüberschreitung bei der Verbindung.",
            UnauthorizedAccessException => "Zugriff verweigert. Die Datei wird möglicherweise von einem anderen Programm verwendet.",
            IOException io when IsDiskFull(io) => "Nicht genügend freier Speicherplatz.",
            _ => e.Message,
        };
    }

    private static bool IsDiskFull(IOException io)
    {
        const int ERROR_DISK_FULL = 0x70, ERROR_HANDLE_DISK_FULL = 0x27;
        int code = io.HResult & 0xFFFF;
        return code is ERROR_DISK_FULL or ERROR_HANDLE_DISK_FULL;
    }
}
