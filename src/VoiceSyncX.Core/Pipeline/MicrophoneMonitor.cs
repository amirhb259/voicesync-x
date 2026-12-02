using System.Diagnostics;
using System.Threading.Channels;
using VoiceSyncX.Core.Audio;
using VoiceSyncX.Core.Settings;
using VoiceSyncX.Core.Vad;

namespace VoiceSyncX.Core.Pipeline;

/// <summary>
/// Detects when the user starts speaking into the microphone (local voice-activity detection only;
/// nothing is recorded, transcribed or stored). Reconnects after device changes or unplugging.
/// </summary>
internal sealed class MicrophoneMonitor : IDisposable
{
    private readonly Func<double> _threshold;
    private readonly Action _onSpeaking;
    private readonly CancellationToken _ct;
    private readonly object _gate = new();
    private readonly SileroVad _vad = new(AppPaths.SileroVadModelPath);
    private readonly Channel<float[]> _channel = Channel.CreateBounded<float[]>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private readonly Task _worker;
    private WasapiAudioSource? _source;
    private bool _disposed;

    public MicrophoneMonitor(Func<double> threshold, Action onSpeaking, CancellationToken ct)
    {
        _threshold = threshold;
        _onSpeaking = onSpeaking;
        _ct = ct;
        _worker = Task.Run(RunAsync, CancellationToken.None);
    }

    /// <summary>(Re)opens the configured microphone; falls back to the default one.</summary>
    public void Restart(AppSettings s)
    {
        lock (_gate)
        {
            if (_disposed || _ct.IsCancellationRequested) return;
            _source?.Dispose();
            _source = null;
            WasapiAudioSource src;
            try { src = WasapiAudioSource.CreateMicrophone(s.MicrophoneDeviceId); }
            catch when (s.MicrophoneDeviceId is not null) { src = WasapiAudioSource.CreateMicrophone(null); }
            src.SamplesAvailable += (_, samples) => _channel.Writer.TryWrite(samples);
            src.Stopped += (stopped, ex) =>
            {
                if (ex is null || _ct.IsCancellationRequested) return;
                Log.Warn($"Microphone stopped: {ex.Message}; reconnecting");
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(1500, _ct).ConfigureAwait(false);
                        Restart(s);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception e) { Log.Warn($"Microphone reconnect failed: {e.Message}"); }
                });
            };
            src.Start();
            _source = src;
            Log.Info($"Microphone monitor on {src.Name}");
        }
    }

    private async Task RunAsync()
    {
        var frame = new float[_vad.FrameSize];
        int fill = 0, run = 0;
        long lastFire = 0;
        try
        {
            await foreach (var chunk in _channel.Reader.ReadAllAsync(_ct).ConfigureAwait(false))
            {
                foreach (var x in chunk)
                {
                    frame[fill++] = x;
                    if (fill < frame.Length) continue;
                    fill = 0;
                    float p = _vad.Process(frame);
                    run = p >= _threshold() ? run + 1 : 0;
                    // About 200 ms of continuous speech on the microphone = the user is replying.
                    if (run >= 6 && Stopwatch.GetElapsedTime(lastFire).TotalMilliseconds > 800)
                    {
                        lastFire = Stopwatch.GetTimestamp();
                        _onSpeaking();
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Error("Microphone monitor failed", ex); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _source?.Dispose();
            _source = null;
        }
        _channel.Writer.TryComplete();
        try { _worker.Wait(TimeSpan.FromSeconds(3)); } catch { /* ignore */ }
        _vad.Dispose();
    }
}
