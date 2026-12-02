using System.Net;
using System.Net.Sockets;

namespace VoiceSyncX.Tests;

/// <summary>Real HTTP server on 127.0.0.1 serving in-memory files (supports Range requests).</summary>
public sealed class LocalHttpServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _cts = new();

    public LocalHttpServer()
    {
        int port = FreePort();
        BaseUrl = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(BaseUrl);
        _listener.Start();
        _ = Task.Run(LoopAsync);
    }

    public string BaseUrl { get; }
    public int Requests;
    /// <summary>If set, the connection is cut after this many body bytes (to test resume).</summary>
    public long? CutAfterBytes { get; set; }

    public void Set(string path, byte[] content) => _files[path.TrimStart('/')] = content;

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); }
            catch { return; }
            Interlocked.Increment(ref Requests);
            try
            {
                var key = ctx.Request.Url!.AbsolutePath.TrimStart('/');
                if (!_files.TryGetValue(key, out var data))
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                    continue;
                }
                long start = 0;
                var range = ctx.Request.Headers["Range"];
                if (range is not null && range.StartsWith("bytes="))
                {
                    start = long.Parse(range[6..].Split('-')[0]);
                    ctx.Response.StatusCode = 206;
                    ctx.Response.AddHeader("Content-Range", $"bytes {start}-{data.Length - 1}/{data.Length}");
                }
                long length = data.Length - start;
                long send = CutAfterBytes is { } cut ? Math.Min(cut, length) : length;
                ctx.Response.ContentLength64 = length;
                await ctx.Response.OutputStream.WriteAsync(data.AsMemory((int)start, (int)send));
                if (send < length)
                {
                    CutAfterBytes = null;
                    ctx.Response.Abort(); // simulate a dropped connection
                    continue;
                }
                ctx.Response.Close();
            }
            catch
            {
                try { ctx.Response.Abort(); } catch { }
            }
        }
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Close();
    }
}
