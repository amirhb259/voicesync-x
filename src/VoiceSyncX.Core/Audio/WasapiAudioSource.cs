using System.Buffers;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VoiceSyncX.Core.Audio;

public enum AudioSourceKind
{
    SystemLoopback,
    ProcessLoopback,
    Microphone,
}

/// <summary>
/// A live WASAPI capture stream (system loopback, per-process loopback or microphone) that delivers
/// 16 kHz mono float samples. Raw audio is processed in memory only and never written to disk.
/// </summary>
public sealed class WasapiAudioSource : IDisposable
{
    public const int TargetSampleRate = 16000;

    private readonly WasapiRecorder _recorder;
    private readonly StreamingResampler _resampler;
    private readonly WaveFormat _format;
    private float[] _mono = new float[4096];
    private int _disposed;

    private WasapiAudioSource(WasapiRecorder recorder, AudioSourceKind kind, string name, uint processId)
    {
        _recorder = recorder;
        Kind = kind;
        Name = name;
        ProcessId = processId;
        _format = recorder.WaveFormat;
        _resampler = new StreamingResampler(_format.SampleRate, TargetSampleRate);
        _recorder.DataAvailable += OnData;
        _recorder.RecordingStopped += (_, e) => Stopped?.Invoke(this, e.Exception);
    }

    public AudioSourceKind Kind { get; }
    public string Name { get; }
    public uint ProcessId { get; }
    public string FormatDescription => $"{_format.SampleRate} Hz, {_format.Channels} ch, {_format.BitsPerSample}-bit {_format.Encoding}";

    /// <summary>Raised on the capture thread with 16 kHz mono samples. Handlers must be fast.</summary>
    public event Action<WasapiAudioSource, float[]>? SamplesAvailable;

    public event Action<WasapiAudioSource, Exception?>? Stopped;

    public static async Task<WasapiAudioSource> CreateSystemLoopbackAsync(string? renderDeviceId)
    {
        using var enumerator = new MMDeviceEnumerator();
        var device = renderDeviceId is null
            ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : enumerator.GetDevice(renderDeviceId);
        var recorder = new WasapiRecorderBuilder()
            .WithDevice(device)
            .WithLoopbackCapture()
            .WithSharedMode()
            .WithBufferLength(60)
            .Build();
        await Task.CompletedTask;
        return new WasapiAudioSource(recorder, AudioSourceKind.SystemLoopback, $"Systemton ({device.FriendlyName})", 0);
    }

    /// <summary>Captures only the audio rendered by <paramref name="processId"/> and its child processes.</summary>
    public static async Task<WasapiAudioSource> CreateProcessLoopbackAsync(uint processId, string displayName)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            throw new PlatformNotSupportedException("Die Aufnahme einzelner Apps erfordert Windows 10 Version 2004 oder neuer.");

        // Process loopback has no mix format, so a format must be requested explicitly;
        // the audio engine converts to it.
        Exception? last = null;
        foreach (var fmt in new[] { WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), new WaveFormat(48000, 16, 2) })
        {
            try
            {
                var recorder = await new WasapiRecorderBuilder()
                    .WithProcessLoopback(processId, ProcessLoopbackMode.IncludeTargetProcessTree)
                    .WithFormat(fmt)
                    .WithBufferLength(60)
                    .BuildAsync()
                    .ConfigureAwait(false);
                return new WasapiAudioSource(recorder, AudioSourceKind.ProcessLoopback, displayName, processId);
            }
            catch (Exception ex)
            {
                last = ex;
            }
        }
        throw new InvalidOperationException($"Der Ton von „{displayName}“ (PID {processId}) kann nicht aufgenommen werden.", last);
    }

    public static WasapiAudioSource CreateMicrophone(string? captureDeviceId)
    {
        using var enumerator = new MMDeviceEnumerator();
        var device = captureDeviceId is null
            ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)
            : enumerator.GetDevice(captureDeviceId);
        var recorder = new WasapiRecorderBuilder()
            .WithDevice(device)
            .WithSharedMode()
            .WithBufferLength(60)
            .Build();
        return new WasapiAudioSource(recorder, AudioSourceKind.Microphone, $"Mikrofon ({device.FriendlyName})", 0);
    }

    public void Start() => _recorder.StartRecording();

    public void Stop()
    {
        try { _recorder.StopRecording(); } catch (Exception ex) { Log.Warn($"Stop {Name}: {ex.Message}"); }
    }

    private void OnData(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        int frameBytes = Math.Max(1, _format.BlockAlign);
        int frames = buffer.Length / frameBytes;
        if (frames == 0) return;
        if (_mono.Length < frames) _mono = new float[Math.Max(frames, _mono.Length * 2)];

        var mono = _mono.AsSpan(0, frames);
        if ((flags & AudioClientBufferFlags.Silent) != 0) mono.Clear();
        else SampleConverter.ToMono(buffer, _format, mono);

        var resampled = _resampler.Process(mono);
        if (resampled.Length > 0) SamplesAvailable?.Invoke(this, resampled);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Stop();
        try { _recorder.Dispose(); } catch { /* device may already be gone */ }
    }
}
