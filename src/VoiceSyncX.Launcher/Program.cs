using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using VoiceSyncX.Update;

namespace VoiceSyncX.Launcher;

/// <summary>
/// VoiceSyncX.exe in the install root: the Start-menu target. Starts the current version,
/// supervises the first start of a freshly installed update and rolls back automatically if it
/// crashes, and implements uninstall.
/// </summary>
internal static class Program
{
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(60);

    [STAThread]
    private static int Main(string[] args)
    {
        var layout = new InstallLayout(AppContext.BaseDirectory);
        var passThrough = new List<string>();
        int? waitPid = null;
        bool uninstall = false, quiet = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--wait-pid" when i + 1 < args.Length && int.TryParse(args[i + 1], out var pid):
                    waitPid = pid;
                    i++;
                    break;
                case "--uninstall":
                    uninstall = true;
                    break;
                case "--quiet":
                    quiet = true;
                    break;
                default:
                    passThrough.Add(args[i]);
                    break;
            }
        }

        try
        {
            if (waitPid is { } p) WaitForExit(p);
            if (uninstall) return Uninstaller.Run(layout, quiet);
            return Launch(layout, passThrough);
        }
        catch (Exception ex)
        {
            Native.Message($"VoiceSync X could not start:\n\n{ex.Message}", error: true);
            return 1;
        }
    }

    private static int Launch(InstallLayout layout, List<string> args)
    {
        var state = layout.LoadState();
        var plan = LaunchPlanner.Plan(state, v => File.Exists(layout.AppExe(v)), layout.IsHealthy);
        var installer = new UpdateInstaller(layout);

        switch (plan.Action)
        {
            case LaunchAction.Broken:
                Native.Message(plan.Reason ?? "VoiceSync X is not installed correctly. Please reinstall it.", error: true);
                return 2;

            case LaunchAction.RollbackThenLaunch:
                installer.Rollback(plan.Reason ?? "Startup failure", markBad: true);
                Start(layout, plan.Version!, args);
                return 0;

            case LaunchAction.Launch:
                if (state.Pending?.Version == plan.Version) installer.ConfirmHealthy(plan.Version!);
                Start(layout, plan.Version!, args);
                return 0;

            case LaunchAction.LaunchAndVerify:
                return LaunchAndVerify(layout, installer, plan.Version!, args);
        }
        return 0;
    }

    /// <summary>Starts a pending version and waits for its health marker; rolls back if it crashes first.</summary>
    private static int LaunchAndVerify(InstallLayout layout, UpdateInstaller installer, string version, List<string> args)
    {
        var state = layout.LoadState();
        state.Pending!.Attempts++;
        layout.SaveState(state); // counted before starting, so a hard crash of everything still counts

        using var process = Start(layout, version, args);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < HealthTimeout)
        {
            if (layout.IsHealthy(version))
            {
                installer.ConfirmHealthy(version);
                return 0;
            }
            if (process.WaitForExit(250))
            {
                if (layout.IsHealthy(version))
                {
                    installer.ConfirmHealthy(version);
                    return 0;
                }
                if (process.ExitCode == 0)
                {
                    // Clean exit before becoming healthy (e.g. user closed it, or handed off to an
                    // already-running instance): not a failure; undo the attempt.
                    var s = layout.LoadState();
                    if (s.Pending is { Version: var v } pending && v == version) pending.Attempts = Math.Max(0, pending.Attempts - 1);
                    layout.SaveState(s);
                    return 0;
                }

                string reason = $"Version {version} exited with code 0x{process.ExitCode:X8} during startup.";
                if (installer.Rollback(reason, markBad: true))
                {
                    var restored = layout.LoadState().Current!;
                    Start(layout, restored, args).Dispose();
                }
                else
                {
                    Native.Message($"{reason}\n\nNo previous version is available to roll back to. Please reinstall VoiceSync X.", error: true);
                }
                return 3;
            }
        }
        // Still running but never reported healthy: leave it pending; the next start re-evaluates.
        return 0;
    }

    private static Process Start(InstallLayout layout, string version, List<string> args)
    {
        var psi = new ProcessStartInfo(layout.AppExe(version))
        {
            UseShellExecute = false,
            WorkingDirectory = layout.AppDirectory(version),
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return Process.Start(psi) ?? throw new InvalidOperationException("Process.Start returned null.");
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(20_000);
        }
        catch (ArgumentException)
        {
            // already gone
        }
    }
}

internal static class Uninstaller
{
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VoiceSyncX";

    public static int Run(InstallLayout layout, bool quiet)
    {
        if (!quiet && !Native.Confirm("Uninstall VoiceSync X?\n\nThe application will be removed from this PC.")) return 0;
        bool removeData = !quiet && Native.Confirm("Also delete downloaded models (several GB) and your settings?\n\nChoose No to keep them for a later reinstall.");

        foreach (var p in Process.GetProcessesByName("VoiceSyncX.App"))
        {
            try
            {
                var path = p.MainModule?.FileName;
                if (path is not null && path.StartsWith(layout.Root, StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(5000);
                }
            }
            catch { /* access denied / exited */ }
            finally { p.Dispose(); }
        }

        TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "VoiceSync X.lnk"));
        TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "VoiceSync X.lnk"));
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); } catch { }
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            run?.DeleteValue("VoiceSyncX", throwOnMissingValue: false);
        }
        catch { }

        if (removeData)
        {
            TryDeleteDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceSyncX"));
            TryDeleteDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoiceSyncX"));
        }

        // This executable lives inside the folder being removed: delete everything else now and
        // let a detached cmd remove the rest once we have exited.
        foreach (var dir in Directory.EnumerateDirectories(layout.Root)) TryDeleteDir(dir);
        foreach (var file in Directory.EnumerateFiles(layout.Root))
            if (!file.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) TryDelete(file);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{layout.Root}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        });

        if (!quiet) Native.Message("VoiceSync X has been uninstalled.", error: false);
        return 0;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDir(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}

internal static partial class Native
{
    private const uint MB_OK = 0x0, MB_YESNO = 0x4, MB_ICONERROR = 0x10, MB_ICONQUESTION = 0x20, MB_ICONINFORMATION = 0x40, MB_SETFOREGROUND = 0x10000;
    private const int IDYES = 6;

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    public static void Message(string text, bool error) =>
        MessageBox(IntPtr.Zero, text, "VoiceSync X", MB_OK | MB_SETFOREGROUND | (error ? MB_ICONERROR : MB_ICONINFORMATION));

    public static bool Confirm(string text) =>
        MessageBox(IntPtr.Zero, text, "VoiceSync X", MB_YESNO | MB_ICONQUESTION | MB_SETFOREGROUND) == IDYES;
}
