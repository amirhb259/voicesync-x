namespace VoiceSyncX.Update;

/// <summary>
/// Per-user, side-by-side install layout (no admin rights needed):
/// <code>
/// %LOCALAPPDATA%\Programs\VoiceSyncX\
///   VoiceSyncX.exe        launcher (Start menu shortcut target, health monitor, rollback)
///   state.json            current / previous / pending version
///   app-1.2.0\            complete application folder per version
///   health\1.2.0.ok       written by the app once a new version started successfully
/// </code>
/// </summary>
public sealed class InstallLayout
{
    public const string AppExeName = "VoiceSyncX.App.exe";
    public const string LauncherExeName = "VoiceSyncX.exe";
    public const string BundledLauncherFolder = "_launcher";

    public InstallLayout(string root) => Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    public string Root { get; }
    public string StatePath => Path.Combine(Root, "state.json");
    public string HealthDirectory => Path.Combine(Root, "health");
    public string LauncherPath => Path.Combine(Root, LauncherExeName);
    public string DownloadsDirectory => Path.Combine(Root, "downloads");

    /// <summary>
    /// %LOCALAPPDATA%\Programs\VoiceSyncX. A test instance (VOICESYNCX_INSTANCE) gets its own parent folder,
    /// so an isolated installation can never land in, or detect, the real one.
    /// </summary>
    public static string DefaultRoot => DefaultRootFor(Uninstall.InstanceName);

    public static string DefaultRootFor(string? instance)
    {
        var programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        return instance is { Length: > 0 }
            ? Path.Combine(programs, "VoiceSyncX-" + instance, "VoiceSyncX")
            : Path.Combine(programs, "VoiceSyncX");
    }

    public string AppDirectory(string version)
    {
        ManifestVersion.RequireStrict(version);
        var dir = Path.GetFullPath(Path.Combine(Root, "app-" + version));
        if (!dir.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Der Versionsordner liegt außerhalb des Installationsordners.");
        return dir;
    }
    public string AppExe(string version) => Path.Combine(AppDirectory(version), AppExeName);
    public string HealthFile(string version) => Path.Combine(HealthDirectory, ManifestVersion.RequireStrict(version) + ".ok");

    public InstallState LoadState() => InstallState.Load(StatePath);
    public void SaveState(InstallState state) => state.Save(StatePath);

    public bool IsHealthy(string version) => ManifestVersion.IsStrict(version) && File.Exists(HealthFile(version));

    public void MarkHealthy(string version)
    {
        Directory.CreateDirectory(HealthDirectory);
        File.WriteAllText(HealthFile(version), DateTimeOffset.UtcNow.ToString("O"));
    }

    /// <summary>
    /// Detects the install layout from the running app's folder (…\app-1.2.0\VoiceSyncX.App.exe).
    /// Returns null for portable / development runs.
    /// </summary>
    public static InstallLayout? FromAppDirectory(string appDirectory, out string? version)
    {
        version = null;
        var dir = new DirectoryInfo(Path.GetFullPath(appDirectory).TrimEnd(Path.DirectorySeparatorChar));
        if (!dir.Name.StartsWith("app-", StringComparison.OrdinalIgnoreCase) || dir.Parent is null) return null;
        var layout = new InstallLayout(dir.Parent.FullName);
        if (!File.Exists(layout.StatePath)) return null;
        version = dir.Name[4..];
        return layout;
    }

    public IEnumerable<string> InstalledVersions() =>
        Directory.Exists(Root)
            ? Directory.EnumerateDirectories(Root, "app-*")
                .Select(d => Path.GetFileName(d)[4..])
                .Where(ManifestVersion.IsStrict)
            : [];
}
