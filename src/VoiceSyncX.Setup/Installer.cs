using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;
using VoiceSyncX.Update;

namespace VoiceSyncX.Setup;

public sealed class InstallOptions
{
    public string Root { get; set; } = InstallLayout.DefaultRoot;
    public bool DesktopShortcut { get; set; } = true;
    public bool StartMenuShortcut { get; set; } = true;
    public bool LaunchAfterInstall { get; set; } = true;
}

/// <summary>Per-user installation (no administrator rights, no services, no drivers).</summary>
public static class Installer
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VoiceSyncX";

    public static string? PayloadVersion
    {
        get
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.version.txt");
            if (s is null) return null;
            using var r = new StreamReader(s);
            return r.ReadToEnd().Trim();
        }
    }

    public static bool HasPayload => PayloadVersion is not null;

    public static string? InstalledVersion(string root)
    {
        var layout = new InstallLayout(root);
        return File.Exists(layout.StatePath) ? layout.LoadState().Current : null;
    }

    public static bool IsAppRunning(string root) =>
        Process.GetProcessesByName("VoiceSyncX.App").Any(p =>
        {
            try { return p.MainModule?.FileName?.StartsWith(root, StringComparison.OrdinalIgnoreCase) == true; }
            catch { return false; }
            finally { p.Dispose(); }
        });

    public static void CloseRunningApp(string root)
    {
        foreach (var p in Process.GetProcessesByName("VoiceSyncX.App"))
        {
            try
            {
                if (p.MainModule?.FileName?.StartsWith(root, StringComparison.OrdinalIgnoreCase) == true)
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(5000);
                }
            }
            catch { /* ignore */ }
            finally { p.Dispose(); }
        }
    }

    public static void Install(InstallOptions o, IProgress<(double Fraction, string Status)> progress)
    {
        var version = PayloadVersion ?? throw new InvalidOperationException("This setup file contains no application payload.");
        var layout = new InstallLayout(o.Root);
        Directory.CreateDirectory(layout.Root);

        progress.Report((0.05, "Preparing…"));
        var tempZip = Path.Combine(Path.GetTempPath(), $"VoiceSyncX-{version}-{Guid.NewGuid():N}.zip");
        try
        {
            using (var src = Resource("payload.package.zip"))
            using (var dst = File.Create(tempZip))
            {
                CopyWithProgress(src, dst, f => progress.Report((0.05 + f * 0.35, "Unpacking…")));
            }

            progress.Report((0.45, "Installing application files…"));
            new UpdateInstaller(layout).InstallInitial(tempZip, version);

            progress.Report((0.85, "Installing launcher…"));
            using (var src = Resource("payload.launcher.exe"))
            using (var dst = File.Create(layout.LauncherPath + ".new"))
            {
                src.CopyTo(dst);
            }
            File.Move(layout.LauncherPath + ".new", layout.LauncherPath, overwrite: true);
        }
        finally
        {
            try { File.Delete(tempZip); } catch { }
        }

        progress.Report((0.92, "Creating shortcuts…"));
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (o.StartMenuShortcut) Shortcut.Create(Path.Combine(programs, "VoiceSync X.lnk"), layout.LauncherPath, layout.Root, "Real-time voice translator");
        if (o.DesktopShortcut) Shortcut.Create(Path.Combine(desktop, "VoiceSync X.lnk"), layout.LauncherPath, layout.Root, "Real-time voice translator");
        else if (File.Exists(Path.Combine(desktop, "VoiceSync X.lnk"))) File.Delete(Path.Combine(desktop, "VoiceSync X.lnk"));

        progress.Report((0.96, "Registering uninstaller…"));
        RegisterUninstall(layout, version);
        progress.Report((1.0, "Done"));
    }

    public static void Launch(string root)
    {
        var layout = new InstallLayout(root);
        Process.Start(new ProcessStartInfo(layout.LauncherPath) { UseShellExecute = false, WorkingDirectory = layout.Root });
    }

    private static void RegisterUninstall(InstallLayout layout, string version)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "VoiceSync X");
        key.SetValue("DisplayVersion", version);
        key.SetValue("Publisher", "VoiceSync X contributors");
        key.SetValue("DisplayIcon", layout.LauncherPath);
        key.SetValue("InstallLocation", layout.Root);
        key.SetValue("UninstallString", $"\"{layout.LauncherPath}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{layout.LauncherPath}\" --uninstall --quiet");
        key.SetValue("URLInfoAbout", "https://github.com/amirhb259/voicesync-x");
        key.SetValue("HelpLink", "https://github.com/amirhb259/voicesync-x/issues");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        long kb = Directory.EnumerateFiles(layout.Root, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1024;
        key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, kb), RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
    }

    private static Stream Resource(string name) =>
        Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Missing payload resource {name}.");

    private static void CopyWithProgress(Stream src, Stream dst, Action<double> report)
    {
        var buffer = new byte[1 << 20];
        long total = src.CanSeek ? src.Length : 0, done = 0;
        int read;
        while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
        {
            dst.Write(buffer, 0, read);
            done += read;
            if (total > 0) report((double)done / total);
        }
    }
}

/// <summary>Creates .lnk files through the documented IShellLinkW COM interface.</summary>
internal static class Shortcut
{
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int cch, IntPtr pfd, uint flags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder args, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder iconPath, int cch, out int iIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pathRel, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    public static void Create(string lnkPath, string target, string workingDir, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetWorkingDirectory(workingDir);
        link.SetDescription(description);
        link.SetIconLocation(target, 0);
        ((IPersistFile)link).Save(lnkPath, true);
        Marshal.FinalReleaseComObject(link);
    }
}
