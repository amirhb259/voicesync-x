using System;
using System.Linq;
using System.Windows;

namespace VoiceSyncX.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;
        if (args.Contains("--silent", StringComparer.OrdinalIgnoreCase))
        {
            // Unattended install: VoiceSyncX-Setup.exe --silent [--dir <Ordner>] [--no-desktop] [--launch]
            // The folder is normalised to a dedicated "VoiceSyncX" subfolder, exactly as in the UI.
            int code = 0;
            try
            {
                var o = new InstallOptions
                {
                    DesktopShortcut = !args.Contains("--no-desktop", StringComparer.OrdinalIgnoreCase),
                    LaunchAfterInstall = args.Contains("--launch", StringComparer.OrdinalIgnoreCase),
                };
                int dir = Array.FindIndex(args, a => a.Equals("--dir", StringComparison.OrdinalIgnoreCase));
                if (dir >= 0 && dir + 1 < args.Length) o.Root = Installer.NormalizeRoot(args[dir + 1]);
                Installer.CloseRunningApp(o.Root);
                Installer.Install(o, new Progress<(double, string)>(_ => { }));
                if (o.LaunchAfterInstall) Installer.Launch(o.Root);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                code = 1;
            }
            Shutdown(code);
            return;
        }

        var window = new SetupWindow();
        MainWindow = window;
        window.Show();
    }
}
