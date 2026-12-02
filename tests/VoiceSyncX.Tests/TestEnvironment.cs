using System.Runtime.CompilerServices;

namespace VoiceSyncX.Tests;

internal static class TestEnvironment
{
    /// <summary>Tests must never write into the user's real diagnostic log.</summary>
    [ModuleInitializer]
    internal static void Init()
    {
        var dir = Path.Combine(Path.GetTempPath(), "VoiceSyncX.Tests", "logs");
        Environment.SetEnvironmentVariable("VOICESYNCX_LOG_DIR", dir);
    }
}
