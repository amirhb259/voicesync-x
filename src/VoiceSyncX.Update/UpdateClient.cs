using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace VoiceSyncX.Update;

public sealed record UpdateCheckResult(UpdateManifest Manifest, bool IsNewer);

public sealed class UpdateVerificationException(string message) : Exception(message);

/// <summary>
/// Fetches the signed manifest from GitHub Releases, verifies it, and downloads + verifies the
/// package. Sends nothing but a plain HTTPS GET (no identifiers, no telemetry).
/// </summary>
public sealed class UpdateClient
{
    public const string DefaultFeed = "https://github.com/amirhb259/voicesync-x/releases/latest/download/";

    private readonly HttpClient _http;
    private readonly Uri _feed;
    private readonly IReadOnlyList<string> _trustedKeys;
    private readonly SemaphoreSlim _downloadGate = new(1, 1);

    public UpdateClient(HttpClient http, Uri? feed = null, IReadOnlyList<string>? trustedKeys = null)
    {
        _http = http;
        _feed = feed ?? new Uri(Environment.GetEnvironmentVariable("VOICESYNCX_UPDATE_FEED") is { Length: > 0 } f ? f : DefaultFeed);
        _trustedKeys = trustedKeys ?? UpdateKeys.Trusted;
    }

    public static HttpClient CreateHttpClient(string currentVersion)
    {
        var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = true, ConnectTimeout = TimeSpan.FromSeconds(15) })
        {
            Timeout = TimeSpan.FromMinutes(30),
        };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("VoiceSyncX", currentVersion));
        return http;
    }

    /// <summary>Returns the verified manifest, or throws <see cref="UpdateVerificationException"/>.</summary>
    public async Task<UpdateCheckResult> CheckAsync(Version currentVersion, CancellationToken ct)
    {
        if (_trustedKeys.Count == 0) throw new UpdateVerificationException("Diese Version enthält keinen Update-Schlüssel; Updates sind deaktiviert.");

        var manifestBytes = await GetBytesAsync(new Uri(_feed, "manifest.json"), 1 << 20, ct).ConfigureAwait(false);
        var sigBytes = await GetBytesAsync(new Uri(_feed, "manifest.json.sig"), 64 << 10, ct).ConfigureAwait(false);

        SignatureFile sig;
        try { sig = SignatureFile.Parse(sigBytes); }
        catch (Exception ex) { throw new UpdateVerificationException("Die Update-Signatur ist nicht lesbar."); }

        if (!ManifestSigner.Verify(manifestBytes, sig, _trustedKeys))
            throw new UpdateVerificationException("Die Signatur des Updates ist ungültig. Das Update wurde abgelehnt.");

        UpdateManifest manifest;
        try { manifest = UpdateManifest.Parse(manifestBytes); }
        catch (Exception ex) { throw new UpdateVerificationException("Die Update-Informationen sind ungültig."); }

        if (manifest.Product != "VoiceSyncX") throw new UpdateVerificationException("Das Update gehört zu einem anderen Produkt.");
        // HTTPS is mandatory. Plain HTTP is accepted only for a loopback feed serving loopback
        // packages (local release testing); the signature + hash still apply in that case.
        if (!Uri.TryCreate(manifest.Package.Url, UriKind.Absolute, out var pkgUrl) ||
            !(pkgUrl.Scheme == Uri.UriSchemeHttps || (pkgUrl.IsLoopback && _feed.IsLoopback)))
            throw new UpdateVerificationException("Das Update-Paket muss über HTTPS geladen werden.");
        if (manifest.Package.Sha256.Length != 64 || manifest.Package.Size <= 0)
            throw new UpdateVerificationException("Das Update enthält keine gültige Prüfsumme.");

        if (!ManifestVersion.IsStrict(manifest.Version))
            throw new UpdateVerificationException("Die Versionsnummer des Updates ist ungültig.");
        if (Environment.OSVersion.Version.Build < manifest.MinimumWindowsBuild)
            throw new UpdateVerificationException($"Dieses Update benötigt Windows-Build {manifest.MinimumWindowsBuild} oder neuer.");

        bool newer = manifest.ParsedVersion > currentVersion;
        return new UpdateCheckResult(manifest, newer);
    }

    /// <summary>Downloads the package and verifies size + SHA-256 against the signed manifest.</summary>
    public async Task<string> DownloadPackageAsync(UpdateManifest manifest, string directory, IProgress<double>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"VoiceSyncX-{ManifestVersion.RequireStrict(manifest.Version)}.zip");
        var part = path + ".part";

        await _downloadGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await DownloadToAsync(manifest, part, progress, ct).ConfigureAwait(false);
        }
        catch
        {
            try { File.Delete(part); } catch { /* never leave an unverified package behind */ }
            throw;
        }
        finally
        {
            _downloadGate.Release();
        }

        File.Move(part, path, overwrite: true);
        return path;
    }

    private async Task DownloadToAsync(UpdateManifest manifest, string part, IProgress<double>? progress, CancellationToken ct)
    {
        using (var response = await _http.GetAsync(manifest.Package.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            await using var src = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 20];
            long total = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > manifest.Package.Size) throw new UpdateVerificationException("Das Update-Paket ist größer als signiert.");
                sha.AppendData(buffer, 0, read);
                await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                progress?.Report((double)total / manifest.Package.Size);
            }
            if (total != manifest.Package.Size) throw new UpdateVerificationException("Die Größe des Update-Pakets stimmt nicht mit der Signatur überein.");
            var hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            if (!hash.Equals(manifest.Package.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new UpdateVerificationException("Die Prüfsumme des Update-Pakets stimmt nicht mit der Signatur überein.");
        }
    }

    private async Task<byte[]> GetBytesAsync(Uri url, int maxBytes, CancellationToken ct)
    {
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > maxBytes) throw new UpdateVerificationException("Die Update-Informationen sind unerwartet groß.");
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        if (bytes.Length > maxBytes) throw new UpdateVerificationException("Die Update-Informationen sind unerwartet groß.");
        return bytes;
    }
}
