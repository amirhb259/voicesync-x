using System.Diagnostics;
using System.Runtime.InteropServices;
using VoiceSyncX.Update;

namespace VoiceSyncX.Launcher;

/// <summary>
/// VoiceSyncX.exe in the install root: the Start-menu target. Starts the current version,
/// supervises the first start of a freshly installed update and rolls back automatically if it
/// crashes, and hands uninstalls to the app's uninstall window.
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
                case "--minimized":
                    passThrough.Add(args[i]);
                    break;
                default:
                    // Unknown arguments are not forwarded to the app.
                    break;
            }
        }

        try
        {
            if (waitPid is { } p) WaitForExit(p);
            if (uninstall) return quiet ? QuietUninstall(layout) : InteractiveUninstall(layout);
            return Launch(layout, passThrough);
        }
        catch (Exception ex)
        {
            Native.Message($"VoiceSync X konnte nicht gestartet werden.\n\n{ex.Message}", error: true);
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
                Native.Message("VoiceSync X ist nicht vollständig installiert. Bitte das Installationsprogramm erneut ausführen.", error: true);
                return 2;

            case LaunchAction.RollbackThenLaunch:
                installer.Rollback(plan.Reason ?? "Startfehler", markBad: true);
                Start(layout, plan.Version!, args).Dispose();
                return 0;

            case LaunchAction.Launch:
                if (state.Pending?.Version == plan.Version) TryConfirm(installer, plan.Version!);
                Start(layout, plan.Version!, args).Dispose();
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
                TryConfirm(installer, version);
                return 0;
            }
            if (!process.WaitForExit(250)) continue;

            if (layout.IsHealthy(version))
            {
                TryConfirm(installer, version);
                return 0;
            }
            if (process.ExitCode == 0)
            {
                // Clean exit before becoming healthy (closed by the user, or handed over to an
                // already running instance): not a failure, undo the attempt.
                var s = layout.LoadState();
                if (s.Pending is { } pending && pending.Version == version) pending.Attempts = Math.Max(0, pending.Attempts - 1);
                layout.SaveState(s);
                return 0;
            }

            string reason = $"Version {version} wurde beim Start mit Fehlercode 0x{process.ExitCode:X8} beendet.";
            if (installer.Rollback(reason, markBad: true))
            {
                Start(layout, layout.LoadState().Current!, args).Dispose();
            }
            else
            {
                Native.Message($"{reason}\n\nEs ist keine vorherige Version vorhanden. Bitte VoiceSync X neu installieren.", error: true);
            }
            return 3;
        }
        // Still running but never reported healthy: leave it pending; the next start decides.
        return 0;
    }

    /// <summary>The app may confirm at the same moment; a failed write here must not look like a start failure.</summary>
    private static void TryConfirm(UpdateInstaller installer, string version)
    {
        try { installer.ConfirmHealthy(version); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static Process Start(InstallLayout layout, string version, List<string> args)
    {
        var psi = new ProcessStartInfo(layout.AppExe(version))
        {
            UseShellExecute = false,
            WorkingDirectory = layout.AppDirectory(version),
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        return Process.Start(psi) ?? throw new InvalidOperationException("Der Prozess konnte nicht gestartet werden.");
    }

    /// <summary>Opens the branded uninstall window of the installed app; falls back to simple dialogs.</summary>
    private static int InteractiveUninstall(InstallLayout layout)
    {
        var state = layout.LoadState();
        if (state.Current is { } v && File.Exists(layout.AppExe(v)))
        {
            Uninstall.StopRunningApp(layout);
            var psi = new ProcessStartInfo(layout.AppExe(v)) { UseShellExecute = false, WorkingDirectory = layout.AppDirectory(v) };
            psi.ArgumentList.Add("--uninstall");
            Process.Start(psi)?.Dispose();
            return 0;
        }

        if (!Native.Confirm("VoiceSync X deinstallieren?\n\nDie Anwendung wird von diesem PC entfernt.")) return 0;
        bool removeData = Native.Confirm("Heruntergeladene Modelle und Einstellungen ebenfalls löschen?\n\n„Nein“ behält sie für eine spätere Neuinstallation.");
        Run(layout, removeData);
        Native.Message("VoiceSync X wurde entfernt.", error: false);
        return 0;
    }

    private static int QuietUninstall(InstallLayout layout)
    {
        Run(layout, removeData: false);
        return 0;
    }

    private static void Run(InstallLayout layout, bool removeData)
    {
        Uninstall.StopRunningApp(layout);
        Uninstall.RemoveRegistrationAndShortcuts();
        Uninstall.RemoveInstalledFiles(layout, keepDirectory: null);
        if (removeData) Uninstall.RemoveUserData();
        Uninstall.ScheduleFinalCleanup(layout, ownAppDirectory: null); // removes this launcher and an empty root
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(30_000);
        }
        catch (ArgumentException)
        {
            // already gone
        }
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
