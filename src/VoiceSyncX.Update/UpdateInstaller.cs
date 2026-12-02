using System.IO.Compression;

namespace VoiceSyncX.Update;

/// <summary>Installs verified packages side by side and switches / rolls back versions atomically.</summary>
public sealed class UpdateInstaller
{
    private readonly InstallLayout _layout;

    public UpdateInstaller(InstallLayout layout) => _layout = layout;

    /// <summary>
    /// Extracts a (hash-verified) package into app-&lt;version&gt; and marks it as the pending current
    /// version. The previous version stays on disk until the new one has proven healthy.
    /// </summary>
    public void Install(string packageZip, string version)
    {
        ManifestVersion.RequireStrict(version); // becomes a folder name: digits and dots only
        var target = _layout.AppDirectory(version);
        var staging = target + ".staging";
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);

        using (var zip = ZipFile.OpenRead(packageZip))
        {
            var stagingFull = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
            foreach (var entry in zip.Entries)
            {
                var dest = Path.GetFullPath(Path.Combine(staging, entry.FullName));
                // Zip-slip protection: never write outside the staging folder.
                if (!dest.StartsWith(stagingFull, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Das Update-Paket enthält einen unzulässigen Pfad ({entry.FullName}).");
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(dest);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: true);
            }
        }

        if (!File.Exists(Path.Combine(staging, InstallLayout.AppExeName)))
        {
            Directory.Delete(staging, recursive: true);
            throw new InvalidDataException($"Das Update-Paket ist unvollständig ({InstallLayout.AppExeName} fehlt).");
        }

        if (Directory.Exists(target))
        {
            // Re-installing the same version (e.g. after a failed attempt): replace it.
            Directory.Delete(target, recursive: true);
        }
        Directory.Move(staging, target);

        var state = _layout.LoadState();
        if (state.Current is not null && state.Current != version) state.Previous = state.Current;
        state.Current = version;
        state.Pending = new PendingVerification { Version = version, Attempts = 0, InstalledAt = DateTimeOffset.UtcNow };
        state.BadVersions.Remove(version);
        try { File.Delete(_layout.HealthFile(version)); } catch { /* not present */ }
        _layout.SaveState(state);
    }

    /// <summary>First install by the setup program: the version is trusted immediately.</summary>
    public void InstallInitial(string packageZip, string version)
    {
        Install(packageZip, version);
        var state = _layout.LoadState();
        state.Pending = null;
        _layout.SaveState(state);
        _layout.MarkHealthy(version);
    }

    /// <summary>Switches back to the previous version. Returns false if there is none on disk.</summary>
    public bool Rollback(string reason, bool markBad)
    {
        var state = _layout.LoadState();
        if (state.Previous is null || state.BadVersions.Contains(state.Previous) || !File.Exists(_layout.AppExe(state.Previous))) return false;
        var from = state.Current ?? "?";
        if (markBad && state.Current is not null && !state.BadVersions.Contains(state.Current)) state.BadVersions.Add(state.Current);
        state.LastRollback = new RollbackRecord { FromVersion = from, ToVersion = state.Previous, Reason = reason, At = DateTimeOffset.UtcNow };
        (state.Current, state.Previous) = (state.Previous, state.Current);
        state.Pending = null;
        _layout.SaveState(state);
        return true;
    }

    /// <summary>Called once a pending version is healthy: clears pending and prunes old folders.</summary>
    public void ConfirmHealthy(string version)
    {
        var state = _layout.LoadState();
        if (state.Pending?.Version == version) state.Pending = null;
        _layout.SaveState(state);
        CleanupOldVersions(state);
    }

    /// <summary>Keeps only current and previous version folders.</summary>
    public void CleanupOldVersions(InstallState state)
    {
        // A version that failed to start is never a rollback target: forget it and free its space.
        if (state.Previous is not null && state.BadVersions.Contains(state.Previous))
        {
            state.Previous = null;
            _layout.SaveState(state);
        }
        foreach (var v in _layout.InstalledVersions().ToList())
        {
            if (v == state.Current || v == state.Previous) continue;
            try { Directory.Delete(_layout.AppDirectory(v), recursive: true); }
            catch (IOException) { /* in use; retried next time */ }
            catch (UnauthorizedAccessException) { }
        }
        foreach (var staging in Directory.EnumerateDirectories(_layout.Root, "app-*.staging"))
        {
            try { Directory.Delete(staging, recursive: true); } catch { /* ignore */ }
        }
    }
}
