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
    private static readonly object FileGate = new();

    public int Schema { get; set; } = 1;
    public string? Current { get; set; }
    public string? Previous { get; set; }
    public PendingVerification? Pending { get; set; }
    public RollbackRecord? LastRollback { get; set; }
    /// <summary>Versions that failed health verification and must not be offered again.</summary>
    public List<string> BadVersions { get; set; } = new();

    /// <summary>
    /// Loads state.json, falling back to the last good copy (state.json.bak) and finally to the
    /// newest installed version folder, so a file damaged by a power loss never bricks the install.
    /// </summary>
    public static InstallState Load(string path)
    {
        lock (FileGate)
        {
            foreach (var candidate in new[] { path, path + ".bak" })
            {
                var state = TryRead(candidate);
                if (state is not null) return state.Sanitized();
            }

            var root = Path.GetDirectoryName(path)!;
            var newest = new InstallLayout(root).InstalledVersions()
                .OrderByDescending(ManifestVersion.Parse)
                .FirstOrDefault(v => File.Exists(Path.Combine(root, "app-" + v, InstallLayout.AppExeName)));
            return new InstallState { Current = newest };
        }
    }

    private static InstallState? TryRead(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var bytes = File.ReadAllBytes(file);
            if (bytes.Length == 0) return null;
            return JsonSerializer.Deserialize(bytes, UpdateJsonContext.Default.InstallState);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Drops anything that is not a strict version (state.json is user-writable).</summary>
    private InstallState Sanitized()
    {
        if (!ManifestVersion.IsStrict(Current)) Current = null;
        if (!ManifestVersion.IsStrict(Previous)) Previous = null;
        if (Pending is not null && !ManifestVersion.IsStrict(Pending.Version)) Pending = null;
        BadVersions = (BadVersions ?? new()).Where(ManifestVersion.IsStrict).ToList();
        return this;
    }

    /// <summary>Atomic, durable write: unique temp file, flushed to disk, then renamed; the previous file is kept as .bak.</summary>
    public void Save(string path)
    {
        lock (FileGate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(this, UpdateJsonContext.Default.InstallState);
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
                    else File.Move(tmp, path);
                    return;
                }
                catch (IOException) when (attempt < 10)
                {
                    // The launcher and the app may write at the same moment; retry briefly.
                    Thread.Sleep(50 * (attempt + 1));
                }
            }
        }
    }
}
