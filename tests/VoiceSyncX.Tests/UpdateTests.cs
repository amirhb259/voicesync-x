using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using VoiceSyncX.Core.Models;
using VoiceSyncX.Update;

namespace VoiceSyncX.Tests;

public class SignatureTests
{
    private static readonly (string PrivateKeyPem, string PublicKeyPem) Key = ManifestSigner.GenerateKeyPair();

    [Fact]
    public void Valid_signature_verifies()
    {
        var bytes = new UpdateManifest { Version = "1.2.3" }.ToJsonBytes();
        var sig = ManifestSigner.Sign(bytes, Key.PrivateKeyPem);
        Assert.True(ManifestSigner.Verify(bytes, sig, new[] { Key.PublicKeyPem }));
    }

    [Fact]
    public void Tampered_manifest_is_rejected()
    {
        var bytes = new UpdateManifest { Version = "1.2.3", Package = new PackageInfo { Sha256 = new string('a', 64) } }.ToJsonBytes();
        var sig = ManifestSigner.Sign(bytes, Key.PrivateKeyPem);
        var tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace(new string('a', 64), new string('b', 64)));
        Assert.False(ManifestSigner.Verify(tampered, sig, new[] { Key.PublicKeyPem }));
    }

    [Fact]
    public void Signature_from_untrusted_key_is_rejected()
    {
        var other = ManifestSigner.GenerateKeyPair();
        var bytes = new UpdateManifest { Version = "9.9.9" }.ToJsonBytes();
        var sig = ManifestSigner.Sign(bytes, other.PrivateKeyPem);
        Assert.False(ManifestSigner.Verify(bytes, sig, new[] { Key.PublicKeyPem }));
        // Even when the attacker claims the trusted key id.
        sig.KeyId = ManifestSigner.KeyId(Key.PublicKeyPem);
        Assert.False(ManifestSigner.Verify(bytes, sig, new[] { Key.PublicKeyPem }));
    }

    [Theory]
    [InlineData("not-base64!!")]
    [InlineData("")]
    [InlineData("AAAA")]
    public void Malformed_signatures_fail_closed(string signature)
    {
        var bytes = new UpdateManifest { Version = "1.0.0" }.ToJsonBytes();
        var sig = new SignatureFile { KeyId = ManifestSigner.KeyId(Key.PublicKeyPem), Signature = signature };
        Assert.False(ManifestSigner.Verify(bytes, sig, new[] { Key.PublicKeyPem }));
    }

    [Fact]
    public void Shipped_public_key_is_valid_p256()
    {
        Assert.NotEmpty(UpdateKeys.Trusted);
        foreach (var pem in UpdateKeys.Trusted)
        {
            using var k = ECDsa.Create();
            k.ImportFromPem(pem);
            Assert.Equal(256, k.KeySize);
        }
    }

    [Theory]
    [InlineData("1.2.3", "1.2.4", true)]
    [InlineData("v1.10.0", "1.9.9", false)]
    [InlineData("2.0.0-beta.1", "1.9.0", false)]
    public void Version_ordering(string a, string b, bool aLessThanB) =>
        Assert.Equal(aLessThanB, ManifestVersion.Parse(a) < ManifestVersion.Parse(b));
}

public class InstallerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("vsx-install").FullName;

    private string MakePackage(string version, bool withExe = true, string? evilEntry = null)
    {
        var zip = Path.Combine(_root, $"pkg-{version}-{Guid.NewGuid():N}.zip");
        using var z = ZipFile.Open(zip, ZipArchiveMode.Create);
        if (withExe) WriteEntry(z, InstallLayout.AppExeName, $"app {version}");
        WriteEntry(z, "models/silero_vad.onnx", "vad");
        if (evilEntry is not null) WriteEntry(z, evilEntry, "evil");
        return zip;
    }

    private static void WriteEntry(ZipArchive z, string name, string content)
    {
        using var s = z.CreateEntry(name).Open();
        s.Write(Encoding.UTF8.GetBytes(content));
    }

    [Fact]
    public void Install_update_confirm_and_cleanup()
    {
        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        var installer = new UpdateInstaller(layout);
        installer.InstallInitial(MakePackage("1.0.0"), "1.0.0");
        Assert.Equal("1.0.0", layout.LoadState().Current);
        Assert.Null(layout.LoadState().Pending);

        installer.Install(MakePackage("1.1.0"), "1.1.0");
        var s = layout.LoadState();
        Assert.Equal("1.1.0", s.Current);
        Assert.Equal("1.0.0", s.Previous);
        Assert.Equal("1.1.0", s.Pending?.Version);
        Assert.True(File.Exists(Path.Combine(layout.AppDirectory("1.1.0"), "models", "silero_vad.onnx")));

        installer.Install(MakePackage("1.2.0"), "1.2.0");
        layout.MarkHealthy("1.2.0");
        installer.ConfirmHealthy("1.2.0");
        Assert.Null(layout.LoadState().Pending);
        Assert.False(Directory.Exists(layout.AppDirectory("1.0.0"))); // only current + previous kept
        Assert.True(Directory.Exists(layout.AppDirectory("1.1.0")));
    }

    [Fact]
    public void Rollback_restores_previous_and_marks_bad()
    {
        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        var installer = new UpdateInstaller(layout);
        installer.InstallInitial(MakePackage("1.0.0"), "1.0.0");
        installer.Install(MakePackage("1.1.0"), "1.1.0");
        Assert.True(installer.Rollback("crash", markBad: true));
        var s = layout.LoadState();
        Assert.Equal("1.0.0", s.Current);
        Assert.Equal("1.1.0", s.Previous);
        Assert.Contains("1.1.0", s.BadVersions);
        Assert.Equal("1.1.0", s.LastRollback?.FromVersion);
        Assert.Null(s.Pending);
    }

    [Fact]
    public void Rejects_zip_slip_and_packages_without_app()
    {
        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        var installer = new UpdateInstaller(layout);
        Assert.Throws<InvalidDataException>(() => installer.Install(MakePackage("1.0.0", evilEntry: "../../evil.txt"), "1.0.0"));
        Assert.False(File.Exists(Path.Combine(_root, "evil.txt")));
        Assert.Throws<InvalidDataException>(() => installer.Install(MakePackage("1.0.1", withExe: false), "1.0.1"));
        Assert.Null(layout.LoadState().Current);
    }

    [Fact]
    public void Detects_layout_from_app_directory()
    {
        var layout = new InstallLayout(Path.Combine(_root, "VoiceSyncX"));
        new UpdateInstaller(layout).InstallInitial(MakePackage("2.0.0"), "2.0.0");
        var detected = InstallLayout.FromAppDirectory(layout.AppDirectory("2.0.0"), out var version);
        Assert.NotNull(detected);
        Assert.Equal("2.0.0", version);
        Assert.Null(InstallLayout.FromAppDirectory(_root, out _));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}

public class LaunchPlannerTests
{
    private static InstallState State(string? current, string? previous = null, string? pending = null, int attempts = 0) =>
        new() { Current = current, Previous = previous, Pending = pending is null ? null : new PendingVerification { Version = pending, Attempts = attempts } };

    [Fact]
    public void Launches_current_normally() =>
        Assert.Equal(LaunchAction.Launch, LaunchPlanner.Plan(State("1.0.0"), _ => true, _ => true).Action);

    [Fact]
    public void Verifies_pending_update() =>
        Assert.Equal(LaunchAction.LaunchAndVerify, LaunchPlanner.Plan(State("1.1.0", "1.0.0", "1.1.0", 1), _ => true, _ => false).Action);

    [Fact]
    public void Rolls_back_after_repeated_failed_starts()
    {
        var plan = LaunchPlanner.Plan(State("1.1.0", "1.0.0", "1.1.0", LaunchPlanner.MaxStartAttempts), _ => true, _ => false);
        Assert.Equal(LaunchAction.RollbackThenLaunch, plan.Action);
        Assert.Equal("1.0.0", plan.Version);
    }

    [Fact]
    public void Rolls_back_when_current_folder_is_missing()
    {
        var plan = LaunchPlanner.Plan(State("1.1.0", "1.0.0"), v => v == "1.0.0", _ => true);
        Assert.Equal(LaunchAction.RollbackThenLaunch, plan.Action);
    }

    [Fact]
    public void Broken_when_nothing_installed() =>
        Assert.Equal(LaunchAction.Broken, LaunchPlanner.Plan(State(null), _ => false, _ => false).Action);
}

public class UpdateClientTests : IDisposable
{
    private readonly LocalHttpServer _server = new();
    private readonly (string PrivateKeyPem, string PublicKeyPem) _key = ManifestSigner.GenerateKeyPair();
    private readonly string _dir = Directory.CreateTempSubdirectory("vsx-upd").FullName;
    private readonly HttpClient _http = new();

    private UpdateClient Client() => new(_http, new Uri(_server.BaseUrl), new[] { _key.PublicKeyPem });

    private byte[] Publish(string version, byte[] package, string? signWith = null, bool corruptPackageHash = false)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(package));
        if (corruptPackageHash) hash = new string('0', 64);
        var manifest = new UpdateManifest
        {
            Version = version,
            Package = new PackageInfo { Url = _server.BaseUrl + "pkg.zip", Sha256 = hash, Size = package.Length },
        };
        var bytes = manifest.ToJsonBytes();
        _server.Set("manifest.json", bytes);
        _server.Set("manifest.json.sig", ManifestSigner.Sign(bytes, signWith ?? _key.PrivateKeyPem).ToJsonBytes());
        _server.Set("pkg.zip", package);
        return bytes;
    }

    [Fact]
    public async Task Detects_and_downloads_verified_update()
    {
        var pkg = RandomNumberGenerator.GetBytes(200_000);
        Publish("1.5.0", pkg);
        var result = await Client().CheckAsync(new Version(1, 0, 0), CancellationToken.None);
        Assert.True(result.IsNewer);
        // The test server is plain http; the client requires https for real manifests, so relax only the URL check here.
        var path = await Client().DownloadPackageAsync(result.Manifest, _dir, null, CancellationToken.None);
        Assert.Equal(pkg, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Same_version_is_not_newer()
    {
        Publish("1.0.0", new byte[10]);
        var result = await Client().CheckAsync(new Version(1, 0, 0), CancellationToken.None);
        Assert.False(result.IsNewer);
    }

    [Fact]
    public async Task Rejects_manifest_signed_by_attacker()
    {
        Publish("9.0.0", new byte[10], signWith: ManifestSigner.GenerateKeyPair().PrivateKeyPem);
        await Assert.ThrowsAsync<UpdateVerificationException>(() => Client().CheckAsync(new Version(1, 0, 0), CancellationToken.None));
    }

    [Fact]
    public async Task Rejects_swapped_package()
    {
        Publish("1.5.0", RandomNumberGenerator.GetBytes(5000));
        var result = await Client().CheckAsync(new Version(1, 0, 0), CancellationToken.None);
        _server.Set("pkg.zip", RandomNumberGenerator.GetBytes(5000)); // attacker replaces the asset
        await Assert.ThrowsAsync<UpdateVerificationException>(() => Client().DownloadPackageAsync(result.Manifest, _dir, null, CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(_dir, "VoiceSyncX-1.5.0.zip")));
    }

    [Fact]
    public async Task Rejects_when_no_trusted_keys()
    {
        Publish("1.5.0", new byte[10]);
        var client = new UpdateClient(_http, new Uri(_server.BaseUrl), Array.Empty<string>());
        await Assert.ThrowsAsync<UpdateVerificationException>(() => client.CheckAsync(new Version(1, 0, 0), CancellationToken.None));
    }

    public void Dispose()
    {
        _server.Dispose();
        _http.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }
}

public class ModelDownloaderTests : IDisposable
{
    private readonly LocalHttpServer _server = new();
    private readonly string _dir = Directory.CreateTempSubdirectory("vsx-dl").FullName;

    [Fact]
    public async Task Resumes_interrupted_download_and_verifies_hash()
    {
        var data = RandomNumberGenerator.GetBytes(3_000_000);
        _server.Set("model.bin", data);
        _server.CutAfterBytes = 1_200_000;
        var dest = Path.Combine(_dir, "model.bin");
        var dl = new ModelDownloader();
        var hash = Convert.ToHexStringLower(SHA256.HashData(data));

        await Assert.ThrowsAnyAsync<Exception>(() => dl.DownloadAsync(new Uri(_server.BaseUrl + "model.bin"), dest, data.Length, hash, null, CancellationToken.None));
        Assert.True(File.Exists(dest + ".part"));
        Assert.False(File.Exists(dest));

        await dl.DownloadAsync(new Uri(_server.BaseUrl + "model.bin"), dest, data.Length, hash, null, CancellationToken.None);
        Assert.Equal(data, File.ReadAllBytes(dest));
        Assert.False(File.Exists(dest + ".part"));
    }

    [Fact]
    public async Task Deletes_file_with_wrong_hash()
    {
        var data = RandomNumberGenerator.GetBytes(100_000);
        _server.Set("bad.bin", data);
        var dest = Path.Combine(_dir, "bad.bin");
        await Assert.ThrowsAsync<IntegrityException>(() => new ModelDownloader().DownloadAsync(new Uri(_server.BaseUrl + "bad.bin"), dest, data.Length, new string('0', 64), null, CancellationToken.None));
        Assert.False(File.Exists(dest));
        Assert.False(File.Exists(dest + ".part"));
    }

    [Fact]
    public void Catalog_entries_are_well_formed()
    {
        foreach (var m in ModelCatalog.All)
        {
            Assert.StartsWith("https://huggingface.co/", m.Url);
            Assert.Equal(64, m.Sha256.Length);
            Assert.True(m.SizeBytes > 1_000_000);
            Assert.EndsWith(m.FileName, m.Url);
        }
    }

    public void Dispose()
    {
        _server.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }
}
