using System.Text.Json;

namespace VoiceSyncX.Update;

public sealed class PendingVerification
{
    public string Version { get; set; } = "";
    public int Attempts { get; set; }
    public DateTimeOffset InstalledAt { get; set; }
}

public sealed class RollbackRecord
{
    public string FromVersion { get; set; } = "";
    public string ToVersion { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset At { get; set; }
    /// <summary>Set once the app has shown the rollback notice to the user.</summary>
    public bool Acknowledged { get; set; }
}

/// <summary>Persistent state of a side-by-side installation (state.json in the install root).</summary>
public sealed class InstallState
{
    public int Schema { get; set; } = 1;
    public string? Current { get; set; }
    public string? Previous { get; set; }
    public PendingVerification? Pending { get; set; }
    public RollbackRecord? LastRollback { get; set; }
    /// <summary>Versions that failed health verification and must not be offered again.</summary>
    public List<string> BadVersions { get; set; } = new();

    public static InstallState Load(string path)
    {
        if (!File.Exists(path)) return new InstallState();
        var bytes = File.ReadAllBytes(path);
        return JsonSerializer.Deserialize(bytes, UpdateJsonContext.Default.InstallState) ?? new InstallState();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(this, UpdateJsonContext.Default.InstallState));
        File.Move(tmp, path, overwrite: true);
    }
}
