using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using VoiceSyncX.Core;
using VoiceSyncX.Update;

namespace VoiceSyncX.App.Services;

/// <summary>App-side update flow: check → verify signature → download → verify hash → install side by side → restart via launcher.</summary>
public sealed class UpdateService : IDisposable
{
    private readonly HttpClient _http;
    private readonly UpdateClient _client;

    public UpdateService()
    {
        CurrentVersion = ManifestVersion.Parse(Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0");
        Layout = InstallLayout.FromAppDirectory(AppContext.BaseDirectory, out var installedVersion);
        InstalledVersion = installedVersion;
        _http = UpdateClient.CreateHttpClient(CurrentVersion.ToString(3));
        _client = new UpdateClient(_http);
    }

    public Version CurrentVersion { get; }
    public InstallLayout? Layout { get; }
    public string? InstalledVersion { get; }

    /// <summary>True when running from the installed side-by-side layout (updates can be applied).</summary>
    public bool IsInstalled => Layout is not null;

    public string ReleasesPage => "https://github.com/amirhb259/voicesync-x/releases";

    public Task<UpdateCheckResult> CheckAsync(CancellationToken ct) => _client.CheckAsync(CurrentVersion, ct);

    public Task<string> DownloadAsync(UpdateManifest manifest, IProgress<double> progress, CancellationToken ct)
    {
        var dir = Layout?.DownloadsDirectory ?? Path.Combine(AppPaths.LocalDataDirectory, "downloads");
        return _client.DownloadPackageAsync(manifest, dir, progress, ct);
    }

    /// <summary>Installs the verified package and restarts through the launcher, which monitors the first start and rolls back on failure.</summary>
    public void InstallAndRestart(string packagePath, UpdateManifest manifest)
    {
        if (Layout is null) throw new InvalidOperationException("Updates can only be installed into an installed copy of VoiceSync X.");
        new UpdateInstaller(Layout).Install(packagePath, manifest.Version);
        try { File.Delete(packagePath); } catch { /* best effort */ }
        Log.Info($"Installed update {manifest.Version}; restarting via launcher.");
        RestartViaLauncher();
    }

    public bool CanRollback
    {
        get
        {
            if (Layout is null) return false;
            var s = Layout.LoadState();
            return s.Previous is not null && File.Exists(Layout.AppExe(s.Previous));
        }
    }

    public string? PreviousVersion => Layout?.LoadState().Previous;

    public void RollbackAndRestart()
    {
        if (Layout is null) return;
        if (!new UpdateInstaller(Layout).Rollback("Rolled back by the user.", markBad: false))
            throw new InvalidOperationException("No previous version is available.");
        RestartViaLauncher();
    }

    private void RestartViaLauncher()
    {
        Process.Start(new ProcessStartInfo(Layout!.LauncherPath)
        {
            UseShellExecute = false,
            ArgumentList = { "--wait-pid", Environment.ProcessId.ToString() },
            WorkingDirectory = Layout.Root,
        });
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>
    /// Called once the app is up and responsive. Writes the health marker the launcher waits for,
    /// confirms a pending update and refreshes the root launcher if this version ships a newer one.
    /// </summary>
    public void ReportHealthy()
    {
        if (Layout is null || InstalledVersion is null) return;
        try
        {
            Layout.MarkHealthy(InstalledVersion);
            var state = Layout.LoadState();
            if (state.Pending?.Version == InstalledVersion) new UpdateInstaller(Layout).ConfirmHealthy(InstalledVersion);
            RefreshLauncher();
        }
        catch (Exception ex)
        {
            Log.Warn($"Health report failed: {ex.Message}");
        }
    }

    /// <summary>Returns (and acknowledges) a rollback that happened since the last start.</summary>
    public RollbackRecord? TakeRollbackNotice()
    {
        if (Layout is null) return null;
        var state = Layout.LoadState();
        if (state.LastRollback is null || state.LastRollback.Acknowledged) return null;
        state.LastRollback.Acknowledged = true;
        Layout.SaveState(state);
        return state.LastRollback;
    }

    public bool IsBadVersion(string version) => Layout?.LoadState().BadVersions.Contains(version) == true;

    private void RefreshLauncher()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, InstallLayout.BundledLauncherFolder, InstallLayout.LauncherExeName);
        if (!File.Exists(bundled) || Layout is null) return;
        var target = Layout.LauncherPath;
        if (File.Exists(target) && Hash(target).SequenceEqual(Hash(bundled))) return;
        // The launcher may still be running (it supervises the first start of an update and exits
        // right after it sees the health marker), so the file can be locked for a moment.
        var staged = target + ".new";
        for (int i = 0; i < 20; i++)
        {
            try
            {
                File.Copy(bundled, staged, overwrite: true);
                File.Move(staged, target, overwrite: true);
                Log.Info("Launcher updated.");
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(1500);
            }
        }
        try { File.Delete(staged); } catch { /* ignore */ }
        Log.Warn("Launcher is still in use; it will be refreshed on the next start.");
    }

    private static byte[] Hash(string path)
    {
        using var fs = File.OpenRead(path);
        return SHA256.HashData(fs);
    }

    public void Dispose() => _http.Dispose();
}
