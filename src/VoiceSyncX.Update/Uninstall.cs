using System.Diagnostics;
using Microsoft.Win32;

namespace VoiceSyncX.Update;

/// <summary>
/// Uninstall that only removes what VoiceSync X created. It never deletes a folder recursively
/// unless it is one of our own version folders; the install root is removed only if it is empty
/// afterwards, so files a user kept in the same folder survive.
/// </summary>
public static class Uninstall
{
    /// <summary>
    /// Optional instance name (environment variable VOICESYNCX_INSTANCE, letters/digits only) so an
    /// automated test installation never shares registry entries or shortcuts with a real one.
    /// </summary>
    public static string? InstanceName =>
        Environment.GetEnvironmentVariable("VOICESYNCX_INSTANCE") is { Length: > 0 and <= 32 } s && s.All(char.IsLetterOrDigit) ? s : null;

    public static string UninstallKey => @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VoiceSyncX" + (InstanceName is { } n ? "." + n : "");
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static string RunValue => "VoiceSyncX" + (InstanceName is { } n ? "." + n : "");
    public static string ShortcutName => InstanceName is { } n ? $"VoiceSync X ({n}).lnk" : "VoiceSync X.lnk";

    public static string StartMenuShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);
    public static string DesktopShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

    // Same overrides as the app (AppPaths), so tests never touch a real user's models or settings.
    public static string LocalDataDirectory => Override("VOICESYNCX_DATA_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceSyncX");
    public static string RoamingDataDirectory => Override("VOICESYNCX_SETTINGS_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoiceSyncX");

    private static string? Override(string variable) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } v ? v : null;

    /// <summary>True if the folder contains a VoiceSync X installation (state file or version folder).</summary>
    public static bool LooksLikeInstall(string root)
    {
        if (!Directory.Exists(root)) return false;
        var layout = new InstallLayout(root);
        return File.Exists(layout.StatePath) || layout.InstalledVersions().Any(v => File.Exists(layout.AppExe(v)));
    }

    /// <summary>True if the folder is missing, empty, or already a VoiceSync X installation.</summary>
    public static bool IsSafeInstallTarget(string root) =>
        !Directory.Exists(root) || !Directory.EnumerateFileSystemEntries(root).Any() || LooksLikeInstall(root);

    /// <summary>Size of downloaded models and settings (shown before the user decides to delete them).</summary>
    public static long UserDataBytes()
    {
        long total = 0;
        foreach (var dir in new[] { LocalDataDirectory, RoamingDataDirectory })
        {
            if (!Directory.Exists(dir)) continue;
            try { total += Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); }
            catch { /* best effort */ }
        }
        return total;
    }

    public static void RemoveRegistrationAndShortcuts()
    {
        TryDeleteFile(StartMenuShortcut);
        TryDeleteFile(DesktopShortcut);
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); } catch { }
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            run?.DeleteValue(RunValue, throwOnMissingValue: false);
        }
        catch { }
    }

    public static void RemoveUserData()
    {
        TryDeleteDirectory(LocalDataDirectory);
        TryDeleteDirectory(RoamingDataDirectory);
    }

    /// <summary>Stops running app instances that live in this installation.</summary>
    public static void StopRunningApp(InstallLayout layout, int exceptProcessId = 0)
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(InstallLayout.AppExeName)))
        {
            try
            {
                if (p.Id == exceptProcessId) continue;
                var file = p.MainModule?.FileName;
                if (file is not null && file.StartsWith(layout.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(5000);
                }
            }
            catch { /* access denied or already exited */ }
            finally { p.Dispose(); }
        }
    }

    /// <summary>
    /// Deletes everything VoiceSync X put into <paramref name="layout"/>'s root except
    /// <paramref name="keepDirectory"/> (the folder of the running process) and the running launcher.
    /// Returns what could not be deleted yet (left for <see cref="ScheduleFinalCleanup"/>).
    /// </summary>
    public static void RemoveInstalledFiles(InstallLayout layout, string? keepDirectory)
    {
        foreach (var version in layout.InstalledVersions().ToList())
        {
            var dir = layout.AppDirectory(version);
            if (keepDirectory is not null && string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetFullPath(keepDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                continue;
            TryDeleteDirectory(dir);
        }
        foreach (var staging in SafeEnumerate(() => Directory.EnumerateDirectories(layout.Root, "app-*.staging")))
            if (ManifestVersion.IsStrict(Path.GetFileName(staging)[4..^8])) TryDeleteDirectory(staging);

        TryDeleteDirectory(layout.HealthDirectory);
        TryDeleteDirectory(layout.DownloadsDirectory);
        TryDeleteFile(layout.StatePath);
        TryDeleteFile(layout.StatePath + ".bak");
        foreach (var tmp in SafeEnumerate(() => Directory.EnumerateFiles(layout.Root, "state.json.*.tmp"))) TryDeleteFile(tmp);
        TryDeleteFile(layout.LauncherPath + ".new");
        if (!IsSameFile(Environment.ProcessPath, layout.LauncherPath)) TryDeleteFile(layout.LauncherPath);
    }

    /// <summary>
    /// PowerShell script run after this process exits. It reads all paths from environment
    /// variables at run time, so no folder name can change the command (no quoting, no % expansion).
    /// </summary>
    internal const string CleanupScript =
        "$ErrorActionPreference='SilentlyContinue';" +
        "Wait-Process -Id ([int]$env:VSX_PID) -Timeout 60;" +
        "Start-Sleep -Milliseconds 500;" +
        "if ($env:VSX_APP) { Remove-Item -LiteralPath $env:VSX_APP -Recurse -Force };" +
        "Remove-Item -LiteralPath $env:VSX_LAUNCHER -Force;" +
        // The root goes only if it is empty: files a user kept there survive.
        "if (-not (Get-ChildItem -LiteralPath $env:VSX_ROOT -Force)) { Remove-Item -LiteralPath $env:VSX_ROOT -Force }";

    /// <summary>
    /// After this process exits, removes the remaining own files (its version folder, the launcher)
    /// and the install root only if it is then empty.
    /// </summary>
    public static void ScheduleFinalCleanup(InstallLayout layout, string? ownAppDirectory, int? waitForProcessId = null)
    {
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new ProcessStartInfo(powershell)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", CleanupScript })
            psi.ArgumentList.Add(a);
        psi.Environment["VSX_PID"] = (waitForProcessId ?? Environment.ProcessId).ToString(System.Globalization.CultureInfo.InvariantCulture);
        psi.Environment["VSX_ROOT"] = layout.Root;
        psi.Environment["VSX_LAUNCHER"] = layout.LauncherPath;
        if (ownAppDirectory is not null && IsOwnVersionFolder(layout, ownAppDirectory)) psi.Environment["VSX_APP"] = Path.GetFullPath(ownAppDirectory).TrimEnd('\\');
        Process.Start(psi)?.Dispose();
    }

    private static bool IsOwnVersionFolder(InstallLayout layout, string dir)
    {
        var info = new DirectoryInfo(Path.GetFullPath(dir).TrimEnd('\\'));
        return info.Parent is not null
            && string.Equals(info.Parent.FullName.TrimEnd('\\'), layout.Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            && info.Name.StartsWith("app-", StringComparison.OrdinalIgnoreCase)
            && ManifestVersion.IsStrict(info.Name[4..]);
    }

    private static bool IsSameFile(string? a, string b) =>
        a is not null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> SafeEnumerate(Func<IEnumerable<string>> f)
    {
        try { return f().ToList(); }
        catch { return []; }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}
