using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace VoiceSyncX.Core.Models;

public readonly record struct DownloadProgress(long BytesDone, long BytesTotal, double BytesPerSecond, string Stage)
{
    public double Fraction => BytesTotal <= 0 ? 0 : Math.Clamp((double)BytesDone / BytesTotal, 0, 1);
}

public sealed class IntegrityException(string message) : Exception(message);

/// <summary>
/// Resumable HTTPS downloader with mandatory SHA-256 verification. Data goes to a ".part" file and
/// is only moved into place after the hash matches.
/// </summary>
public sealed class ModelDownloader
{
    private readonly HttpClient _http;

    public ModelDownloader(HttpClient? http = null)
    {
        _http = http ?? CreateClient();
    }

    public static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.None,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            ConnectTimeout = TimeSpan.FromSeconds(20),
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("VoiceSyncX", typeof(ModelDownloader).Assembly.GetName().Version?.ToString(3) ?? "1.0"));
        return client;
    }

    public Task DownloadAsync(ModelInfo model, IProgress<DownloadProgress>? progress, CancellationToken ct) =>
        DownloadAsync(new Uri(model.Url), model.LocalPath, model.SizeBytes, model.Sha256, progress, ct);

    public async Task DownloadAsync(Uri url, string destination, long expectedSize, string expectedSha256, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var part = destination + ".part";

        long existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (existing > expectedSize)
        {
            File.Delete(part);
            existing = 0;
        }

        if (existing < expectedSize)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

            if (existing > 0 && response.StatusCode == HttpStatusCode.OK)
            {
                existing = 0; // server ignored the range: restart
            }
            else if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                File.Delete(part);
                throw new IOException("Der Server hat das Fortsetzen abgelehnt. Bitte erneut versuchen.");
            }
            response.EnsureSuccessStatusCode();

            await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var file = new FileStream(part, existing > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true);

            var buffer = new byte[1 << 20];
            long done = existing;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long windowStartBytes = done;
            double rate = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                if (done > expectedSize) throw new IntegrityException("Der Download ist größer als erwartet und wurde abgebrochen.");
                if (sw.ElapsedMilliseconds >= 500)
                {
                    rate = (done - windowStartBytes) / sw.Elapsed.TotalSeconds;
                    windowStartBytes = done;
                    sw.Restart();
                    progress?.Report(new DownloadProgress(done, expectedSize, rate, "Downloading"));
                }
            }
            progress?.Report(new DownloadProgress(done, expectedSize, rate, "Downloading"));
        }

        progress?.Report(new DownloadProgress(expectedSize, expectedSize, 0, "Verifying"));
        var actualSize = new FileInfo(part).Length;
        if (actualSize != expectedSize)
            throw new IOException($"Download unvollständig ({actualSize:N0} von {expectedSize:N0} Bytes). Erneut starten, um fortzusetzen.");

        var hash = await ComputeSha256Async(part, ct).ConfigureAwait(false);
        if (!hash.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(part);
            throw new IntegrityException($"Prüfsumme von {Path.GetFileName(destination)} stimmt nicht (erwartet {expectedSha256[..12]}…, erhalten {hash[..12]}…). Die Datei wurde gelöscht.");
        }

        File.Move(part, destination, overwrite: true);
        progress?.Report(new DownloadProgress(expectedSize, expectedSize, 0, "Done"));
    }

    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }
}
