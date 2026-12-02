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
        try
        {
            Layout = InstallLayout.FromAppDirectory(AppContext.BaseDirectory, out var installedVersion);
            InstalledVersion = ManifestVersion.IsStrict(installedVersion) ? installedVersion : null;
            if (InstalledVersion is null) Layout = null;
        }
        catch (Exception ex)
        {
            Log.Warn($"Install layout not detected: {ex.Message}");
            Layout = null;
        }
        _http = UpdateClient.CreateHttpClient(CurrentVersion.ToString(3));
        _client = new UpdateClient(_http);
    }

    public Version CurrentVersion { get; }
    public InstallLayout? Layout { get; }
    public string? InstalledVersion { get; }

    /// <summary>True when running from the installed side-by-side layout (updates can be applied).</summary>
    public bool IsInstalled => Layout is not null;

    public string ReleasesPage => "https://github.com/amirhb259/voicesync-x/releases";

    /// <summary>Set by the app: saves settings, releases models and the tray icon before a restart.</summary>
    public Func<Task>? PrepareShutdownAsync { get; set; }

    public Task<UpdateCheckResult> CheckAsync(CancellationToken ct) => _client.CheckAsync(CurrentVersion, ct);

    public Task<string> DownloadAsync(UpdateManifest manifest, IProgress<double> progress, CancellationToken ct)
    {
        var dir = Layout?.DownloadsDirectory ?? Path.Combine(AppPaths.LocalDataDirectory, "downloads");
        return _client.DownloadPackageAsync(manifest, dir, progress, ct);
    }

    /// <summary>Installs the verified package off the UI thread, then restarts through the launcher, which watches the first start and rolls back on failure.</summary>
    public async Task InstallAndRestartAsync(string packagePath, UpdateManifest manifest)
    {
        if (Layout is null) throw new InvalidOperationException("Updates können nur in einer installierten Version eingespielt werden.");
        var layout = Layout;
        await Task.Run(() =>
        {
            new UpdateInstaller(layout).Install(packagePath, manifest.Version);
            try { File.Delete(packagePath); } catch { /* best effort */ }
        }).ConfigureAwait(true);
        Log.Info($"Installed update {manifest.Version}; restarting via launcher.");
        await RestartViaLauncherAsync().ConfigureAwait(true);
    }

    public bool CanRollback
    {
        get
        {
            if (Layout is null) return false;
            var s = Layout.LoadState();
            return s.Previous is not null && !s.BadVersions.Contains(s.Previous) && File.Exists(Layout.AppExe(s.Previous));
        }
    }

    public string? PreviousVersion => Layout?.LoadState().Previous;

    public async Task RollbackAndRestartAsync()
    {
        if (Layout is null) return;
        if (!new UpdateInstaller(Layout).Rollback("Vom Benutzer wiederhergestellt.", markBad: false))
            throw new InvalidOperationException("Es ist keine vorherige Version vorhanden.");
        await RestartViaLauncherAsync().ConfigureAwait(true);
    }

    private async Task RestartViaLauncherAsync()
    {
        if (PrepareShutdownAsync is { } prepare)
        {
            try { await prepare().ConfigureAwait(true); }
            catch (Exception ex) { Log.Warn($"Shutdown preparation: {ex.Message}"); }
        }
        var psi = new ProcessStartInfo(Layout!.LauncherPath)
        {
            UseShellExecute = false,
            WorkingDirectory = Layout.Root,
        };
        psi.ArgumentList.Add("--wait-pid");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        Process.Start(psi)?.Dispose();
        System.Windows.Application.Current.Shutdown();
        // Native audio or GPU threads must not keep this process alive while the launcher waits.
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            Environment.Exit(0);
        });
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
            if (state.Pending?.Version == InstalledVersion)
            {
                // The launcher confirms too; give it a moment so both do not write at once.
                Thread.Sleep(1500);
                if (Layout.LoadState().Pending?.Version == InstalledVersion) new UpdateInstaller(Layout).ConfirmHealthy(InstalledVersion);
            }
            else if (state.Pending is null)
            {
                // Healthy and settled: remove folders of failed or outdated versions.
                new UpdateInstaller(Layout).CleanupOldVersions(Layout.LoadState());
            }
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
        try
        {
            var state = Layout.LoadState();
            if (state.LastRollback is null || state.LastRollback.Acknowledged) return null;
            state.LastRollback.Acknowledged = true;
            Layout.SaveState(state);
            return state.LastRollback;
        }
        catch (Exception ex)
        {
            Log.Warn($"Rollback notice: {ex.Message}");
            return null;
        }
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
