using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using VoiceSyncX.Core;
using VoiceSyncX.Core.Asr;
using VoiceSyncX.Core.Models;
using VoiceSyncX.Core.Pipeline;
using VoiceSyncX.Core.Settings;
using VoiceSyncX.Update;

namespace VoiceSyncX.Tests;

/// <summary>Regression tests for the findings of the 1.1.0 security and correctness audit.</summary>
public class VersionValidationTests
{
    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData("12.34.567", true)]
    [InlineData("1.0", false)]
    [InlineData("1.0.0-beta", false)]
    [InlineData("1.0.1-x\\..\\..\\Documents", false)]
    [InlineData("1.0.0/../x", false)]
    [InlineData("..", false)]
    [InlineData("", false)]
    public void Strict_versions_only(string version, bool ok) => Assert.Equal(ok, ManifestVersion.IsStrict(version));

    [Fact]
    public void Install_layout_rejects_path_traversal_in_versions()
    {
        var layout = new InstallLayout(Path.Combine(Path.GetTempPath(), "vsx-layout-test"));
        Assert.Throws<FormatException>(() => layout.AppDirectory("1.0.1-x\\..\\..\\Documents"));
        Assert.Throws<FormatException>(() => layout.HealthFile("..\\..\\evil"));
        Assert.False(layout.IsHealthy("1.0.0-../../x"));
        Assert.StartsWith(layout.Root, layout.AppDirectory("1.2.3"));
    }
}

public class InstallStateRobustnessTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("vsx-state").FullName;

    [Fact]
    public void Corrupt_state_falls_back_to_backup()
    {
        var layout = new InstallLayout(_root);
        layout.SaveState(new InstallState { Current = "1.0.0" });
        layout.SaveState(new InstallState { Current = "1.1.0", Previous = "1.0.0" }); // 1.0.0 state → .bak
        File.WriteAllText(layout.StatePath, "\0\0garbage");
        var s = layout.LoadState();
        Assert.Equal("1.0.0", s.Current);
    }

    [Fact]
    public void Missing_state_recovers_newest_installed_version()
    {
        var layout = new InstallLayout(_root);
        foreach (var v in new[] { "1.0.0", "1.2.0" })
        {
            Directory.CreateDirectory(layout.AppDirectory(v));
            File.WriteAllText(layout.AppExe(v), "exe");
        }
        File.WriteAllText(layout.StatePath, "");
        Assert.Equal("1.2.0", layout.LoadState().Current);
    }

    [Fact]
    public void Tampered_versions_in_state_are_ignored()
    {
        var layout = new InstallLayout(_root);
        File.WriteAllText(layout.StatePath, "{\"current\":\"..\\\\..\\\\x\",\"previous\":\"1.0.0\",\"badVersions\":[\"../a\",\"1.0.1\"]}");
        var s = layout.LoadState();
        Assert.Null(s.Current);
        Assert.Equal("1.0.0", s.Previous);
        Assert.Equal(new[] { "1.0.1" }, s.BadVersions);
    }

    [Fact]
    public void Concurrent_saves_do_not_fail()
    {
        var layout = new InstallLayout(_root);
        Parallel.For(0, 40, i => layout.SaveState(new InstallState { Current = $"1.0.{i}" }));
        Assert.NotNull(layout.LoadState().Current);
        Assert.Empty(Directory.EnumerateFiles(_root, "state.json.*.tmp"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}

public class UninstallSafetyTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("vsx-uninst").FullName;

    private string MakePackage(string version)
    {
        var zip = Path.Combine(Path.GetTempPath(), $"vsx-pkg-{Guid.NewGuid():N}.zip");
        using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
        using (var s = z.CreateEntry(InstallLayout.AppExeName).Open()) s.Write(Encoding.UTF8.GetBytes(version));
        return zip;
    }

    [Fact]
    public void Removes_only_own_files_and_keeps_user_files()
    {
        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        var installer = new UpdateInstaller(layout);
        installer.InstallInitial(MakePackage("1.0.0"), "1.0.0");
        installer.Install(MakePackage("1.1.0"), "1.1.0");
        File.WriteAllText(layout.LauncherPath, "launcher");
        var userFile = Path.Combine(layout.Root, "my-notes.txt");
        var userDir = Path.Combine(layout.Root, "MyStuff");
        File.WriteAllText(userFile, "keep me");
        Directory.CreateDirectory(userDir);
        File.WriteAllText(Path.Combine(userDir, "a.txt"), "keep me too");

        Uninstall.RemoveInstalledFiles(layout, keepDirectory: null);

        Assert.True(File.Exists(userFile));
        Assert.True(File.Exists(Path.Combine(userDir, "a.txt")));
        Assert.False(Directory.Exists(layout.AppDirectory("1.0.0")));
        Assert.False(Directory.Exists(layout.AppDirectory("1.1.0")));
        Assert.False(File.Exists(layout.StatePath));
        Assert.False(File.Exists(layout.LauncherPath));
        Assert.False(Directory.Exists(layout.HealthDirectory));
    }

    [Fact]
    public void Keeps_the_running_version_folder_for_the_final_cleanup()
    {
        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        new UpdateInstaller(layout).InstallInitial(MakePackage("2.0.0"), "2.0.0");
        Uninstall.RemoveInstalledFiles(layout, keepDirectory: layout.AppDirectory("2.0.0") + "\\");
        Assert.True(Directory.Exists(layout.AppDirectory("2.0.0")));
    }

    [Fact]
    public void Refuses_foreign_non_empty_folders_as_install_target()
    {
        var foreign = Path.Combine(_root, "Tools");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "important.exe"), "x");
        Assert.False(Uninstall.IsSafeInstallTarget(foreign));
        Assert.True(Uninstall.IsSafeInstallTarget(Path.Combine(_root, "does-not-exist")));

        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        new UpdateInstaller(layout).InstallInitial(MakePackage("1.0.0"), "1.0.0");
        Assert.True(Uninstall.IsSafeInstallTarget(layout.Root)); // existing install = repair/update
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}

public class UpdateClientHardeningTests : IDisposable
{
    private readonly LocalHttpServer _server = new();
    private readonly (string PrivateKeyPem, string PublicKeyPem) _key = ManifestSigner.GenerateKeyPair();
    private readonly string _dir = Directory.CreateTempSubdirectory("vsx-upd2").FullName;
    private readonly HttpClient _http = new();

    private void Publish(UpdateManifest m)
    {
        var bytes = m.ToJsonBytes();
        _server.Set("manifest.json", bytes);
        _server.Set("manifest.json.sig", ManifestSigner.Sign(bytes, _key.PrivateKeyPem).ToJsonBytes());
    }

    private UpdateClient Client() => new(_http, new Uri(_server.BaseUrl), new[] { _key.PublicKeyPem });

    [Fact]
    public async Task Removes_partial_download_on_hash_mismatch()
    {
        var pkg = RandomNumberGenerator.GetBytes(50_000);
        _server.Set("pkg.zip", pkg);
        var m = new UpdateManifest { Version = "1.5.0", Package = new PackageInfo { Url = _server.BaseUrl + "pkg.zip", Size = pkg.Length, Sha256 = new string('0', 64) } };
        await Assert.ThrowsAsync<UpdateVerificationException>(() => Client().DownloadPackageAsync(m, _dir, null, CancellationToken.None));
        Assert.Empty(Directory.EnumerateFiles(_dir));
    }

    [Fact]
    public async Task Rejects_signed_manifest_with_path_like_version()
    {
        Publish(new UpdateManifest { Version = "9.9.9-x\\..\\..\\evil", Package = new PackageInfo { Url = _server.BaseUrl + "p", Size = 1, Sha256 = new string('a', 64) } });
        await Assert.ThrowsAsync<UpdateVerificationException>(() => Client().CheckAsync(new Version(1, 0, 0), CancellationToken.None));
    }

    [Fact]
    public async Task Rejects_update_for_newer_windows_build()
    {
        Publish(new UpdateManifest { Version = "1.5.0", MinimumWindowsBuild = 999_999, Package = new PackageInfo { Url = _server.BaseUrl + "p", Size = 1, Sha256 = new string('a', 64) } });
        var ex = await Assert.ThrowsAsync<UpdateVerificationException>(() => Client().CheckAsync(new Version(1, 0, 0), CancellationToken.None));
        Assert.Contains("Windows", ex.Message);
    }

    public void Dispose()
    {
        _server.Dispose();
        _http.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }
}

public class FilterRefinementTests
{
    private static Recognition R(string text, float p, float nsp) => new(text, "en", 1, p, nsp, TimeSpan.Zero);

    [Fact]
    public void Confident_short_replies_are_kept() => Assert.Equal("Thank you!", TranscriptFilter.Clean(R("Thank you!", 0.9f, 0.02f)));

    [Fact]
    public void Unsure_short_phrases_are_dropped() => Assert.Null(TranscriptFilter.Clean(R("Thank you.", 0.6f, 0.4f)));

    [Fact]
    public void Credits_are_always_dropped() => Assert.Null(TranscriptFilter.Clean(R("Untertitel im Auftrag des ZDF, 2018", 0.95f, 0.0f)));
}

/// <summary>Uses a private data folder (environment variable), so it runs serialised with the model tests.</summary>
[Collection("models")]
public sealed class PipelineFailureTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("vsx-data").FullName;
    private readonly string? _previous = Environment.GetEnvironmentVariable("VOICESYNCX_DATA_DIR");

    public PipelineFailureTests() => Environment.SetEnvironmentVariable("VOICESYNCX_DATA_DIR", _data);

    [Fact]
    public async Task Corrupt_models_end_in_error_state_and_start_can_be_retried()
    {
        // Files with the right size but garbage content (what a damaged download looks like).
        foreach (var id in new[] { "whisper-base-q8", "qwen3.5-4b-q4km" })
        {
            var m = ModelCatalog.Find(id)!;
            Directory.CreateDirectory(Path.GetDirectoryName(m.LocalPath)!);
            using var fs = new FileStream(m.LocalPath, FileMode.Create);
            fs.SetLength(m.SizeBytes);
        }
        var settings = new AppSettings { SpeechModelId = "whisper-base-q8", TranslationModelId = "qwen3.5-4b-q4km", Backend = ComputeBackend.Auto, HideOnMicSpeech = false };
        // Backend stays Auto: the native backend can only be chosen once per process, and the model tests share it.
        await using var pipeline = new TranslationPipeline();

        var first = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.StartAsync(settings));
        Assert.Equal(PipelineState.Error, pipeline.State);
        Assert.Contains("konnte nicht geladen werden", first.Message);

        // Previously the pipeline stayed in "Loading" and every further start silently did nothing.
        var second = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.StartAsync(settings));
        Assert.Equal(PipelineState.Error, pipeline.State);
        Assert.Contains("konnte nicht geladen werden", second.Message);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("VOICESYNCX_DATA_DIR", _previous);
        try { Directory.Delete(_data, true); } catch { }
    }
}

public class InstallLayoutPathTests
{
    [Fact]
    public void Test_instance_never_shares_the_default_install_folder()
    {
        var real = InstallLayout.DefaultRootFor(null);
        var test = InstallLayout.DefaultRootFor("design");
        Assert.NotEqual(real, test, StringComparer.OrdinalIgnoreCase);
        Assert.False(test.StartsWith(real + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("VoiceSyncX", Path.GetFileName(test)); // keeps the dedicated-subfolder rule of the installer
    }

    [Fact]
    public void Root_with_trailing_separator_works_like_the_launcher_passes_it()
    {
        // AppContext.BaseDirectory (used by the launcher) always ends with a backslash.
        var dir = Path.Combine(Path.GetTempPath(), "vsx-trailing", "VoiceSyncX") + Path.DirectorySeparatorChar;
        var layout = new InstallLayout(dir);
        Assert.False(layout.Root.EndsWith(Path.DirectorySeparatorChar));
        Assert.Equal(Path.Combine(layout.Root, "app-1.2.3"), layout.AppDirectory("1.2.3"));
    }
}

public class BadVersionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("vsx-bad").FullName;

    private string Package(string v)
    {
        var zip = Path.Combine(_root, $"p-{v}.zip");
        using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
        using (var s = z.CreateEntry(InstallLayout.AppExeName).Open()) s.Write(Encoding.UTF8.GetBytes(v));
        return zip;
    }

    [Fact]
    public void Failed_version_is_never_a_rollback_target_and_is_cleaned_up()
    {
        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        var installer = new UpdateInstaller(layout);
        installer.InstallInitial(Package("1.1.1"), "1.1.1");
        installer.Install(Package("1.1.2"), "1.1.2");
        Assert.True(installer.Rollback("crash", markBad: true)); // now current 1.1.1, previous 1.1.2 (bad)

        Assert.False(installer.Rollback("user", markBad: false)); // must not go back to the bad one
        Assert.Equal(LaunchAction.Launch, LaunchPlanner.Plan(layout.LoadState(), _ => true, _ => true).Action);

        installer.CleanupOldVersions(layout.LoadState());
        Assert.Null(layout.LoadState().Previous);
        Assert.False(Directory.Exists(layout.AppDirectory("1.1.2")));
        Assert.True(Directory.Exists(layout.AppDirectory("1.1.1")));
    }

    [Fact]
    public void Missing_current_does_not_fall_back_to_a_bad_version()
    {
        var state = new InstallState { Current = "2.0.0", Previous = "1.9.0", BadVersions = { "1.9.0" } };
        Assert.Equal(LaunchAction.Broken, LaunchPlanner.Plan(state, v => v == "1.9.0", _ => true).Action);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}

public class FinalCleanupTests
{
    private static InstallLayout MakeInstall(string parent, bool withUserFile)
    {
        var layout = new InstallLayout(Path.Combine(parent, "VoiceSyncX"));
        Directory.CreateDirectory(Path.Combine(layout.AppDirectory("1.0.0"), "runtimes"));
        File.WriteAllText(Path.Combine(layout.AppDirectory("1.0.0"), "a.dll"), "x");
        File.WriteAllText(Path.Combine(layout.AppDirectory("1.0.0"), "runtimes", "b.dll"), "x");
        File.WriteAllText(layout.LauncherPath, "launcher");
        if (withUserFile) File.WriteAllText(Path.Combine(layout.Root, "meine notizen.txt"), "behalten");
        return layout;
    }

    private static Process Stand_in_for_the_running_app() =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 4 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Waits_for_the_process_then_removes_only_own_files(bool withUserFile)
    {
        var parent = Path.Combine(Path.GetTempPath(), $"vsx cleanup 100% & Co's {Guid.NewGuid():N}");
        try
        {
            var layout = MakeInstall(parent, withUserFile);
            using var app = Stand_in_for_the_running_app();
            Uninstall.ScheduleFinalCleanup(layout, layout.AppDirectory("1.0.0"), waitForProcessId: app.Id);

            await Task.Delay(1500);
            Assert.False(app.HasExited);
            Assert.True(File.Exists(Path.Combine(layout.AppDirectory("1.0.0"), "a.dll")), "nothing may be deleted while the app still runs");

            await app.WaitForExitAsync();
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (Directory.Exists(layout.AppDirectory("1.0.0")) && DateTime.UtcNow < deadline) await Task.Delay(250);
            await Task.Delay(1500);

            Assert.False(Directory.Exists(layout.AppDirectory("1.0.0")));
            Assert.False(File.Exists(layout.LauncherPath));
            Assert.Equal(withUserFile, Directory.Exists(layout.Root));
            if (withUserFile) Assert.True(File.Exists(Path.Combine(layout.Root, "meine notizen.txt")));
            Assert.True(Directory.Exists(parent), "the folder above the install is never touched");
        }
        finally
        {
            try { Directory.Delete(parent, true); } catch { }
        }
    }
}

public class ReleaseNotesTests
{
    [Fact]
    public void Wrapped_list_items_stay_one_bullet()
    {
        const string notes = "### Neu\r\n- Komplett neue visuelle Identität: neues Logo, ruhiger\r\n  Mint-Akzent, kompakte Bedienelemente.\r\n- **Seitenleiste** mit `Übersicht`\r\n- Drittes\r\n- Viertes\r\n";
        var bullets = ReleaseNotes.Summarize(notes);
        Assert.Equal(3, bullets.Count);
        Assert.Equal("Komplett neue visuelle Identität: neues Logo, ruhiger Mint-Akzent, kompakte Bedienelemente.", bullets[0]);
        Assert.Equal("Seitenleiste mit Übersicht", bullets[1]);
        Assert.Equal("Drittes", bullets[2]);
    }

    [Fact]
    public void Empty_notes_fall_back_to_a_neutral_line()
    {
        Assert.Equal(new[] { ReleaseNotes.Fallback }, ReleaseNotes.Summarize(null));
        Assert.Equal(new[] { ReleaseNotes.Fallback }, ReleaseNotes.Summarize("### Neu\n\n"));
    }
}
