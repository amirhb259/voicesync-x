using System.Diagnostics;
using System.Threading.Channels;
using VoiceSyncX.Core.Asr;
using VoiceSyncX.Core.Audio;
using VoiceSyncX.Core.Models;
using VoiceSyncX.Core.Settings;
using VoiceSyncX.Core.Translation;
using VoiceSyncX.Core.Vad;

namespace VoiceSyncX.Core.Pipeline;

public enum PipelineState
{
    Stopped,
    Loading,
    Listening,
    Error,
}

public sealed record Subtitle(
    long Id,
    string Text,
    string Original,
    string SourceLanguage,
    string TargetLanguage,
    string SourceName,
    TimeSpan SpeechDuration,
    TimeSpan RecognitionTime,
    TimeSpan TranslationTime,
    TimeSpan Latency,
    DateTimeOffset Time);

/// <summary>
/// Capture → VAD segmentation → Whisper (language ID + transcription) → LLM translation.
/// Recognition and translation run as two pipelined stages so a new utterance can be recognised
/// while the previous one is being translated.
/// </summary>
public sealed class TranslationPipeline : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly List<SourceWorker> _sources = new();
    private WhisperRecognizer? _asr;
    private LlmTranslator? _mt;
    private string? _asrKey, _mtKey;
    private volatile AppSettings _settings = new();
    private CancellationTokenSource? _cts;
    private Channel<SpeechSegment>? _segments;
    private Channel<(SpeechSegment Segment, Recognition Rec, string Text)>? _transcripts;
    private Task? _asrTask, _mtTask, _scanTask;
    private WasapiAudioSource? _mic;
    private SileroVad? _micVad;
    private Channel<float[]>? _micChannel;
    private Task? _micTask;
    private long _nextId;

    public event Action<Subtitle>? SubtitleReady;
    public event Action<PipelineState, string>? StateChanged;
    public event Action? UserSpeaking;
    public event Action<string>? Notice;
    /// <summary>Speech probability per active source (0..1), for a level indicator.</summary>
    public event Action<float>? SpeechLevel;

    public PipelineState State { get; private set; } = PipelineState.Stopped;
    public string StatusText { get; private set; } = "Stopped";
    public string? SpeechRuntime => _asr?.RuntimeDescription;
    public string? TranslationRuntime => _mt?.Backend;
    public IReadOnlyList<string> ActiveSources
    {
        get { lock (_gate) return _sources.Select(s => s.Source.Name).ToList(); }
    }

    /// <summary>Applies settings that can change while running (target language, filters...).</summary>
    public void UpdateLiveSettings(AppSettings settings) => _settings = settings;

    public async Task StartAsync(AppSettings settings, CancellationToken ct = default)
    {
        if (State is PipelineState.Listening or PipelineState.Loading) return;
        _settings = settings;
        try
        {
            SetState(PipelineState.Loading, "Loading models…");
            await EnsureModelsAsync(settings, ct).ConfigureAwait(false);

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _segments = Channel.CreateBounded<SpeechSegment>(new BoundedChannelOptions(6) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
            _transcripts = Channel.CreateBounded<(SpeechSegment, Recognition, string)>(new BoundedChannelOptions(6) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true });

            _asrTask = Task.Run(() => RecognitionLoopAsync(token), token);
            _mtTask = Task.Run(() => TranslationLoopAsync(token), token);

            await StartCaptureAsync(settings, token).ConfigureAwait(false);
            if (settings.HideOnMicSpeech) StartMicrophoneMonitor(settings, token);

            SetState(PipelineState.Listening, DescribeListening());
            Log.Info($"Pipeline started: {StatusText}; target {settings.TargetLanguage}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Error("Pipeline start failed", ex);
            await StopInternalAsync().ConfigureAwait(false);
            SetState(PipelineState.Error, ex.Message);
            throw;
        }
    }

    public async Task StopAsync()
    {
        await StopInternalAsync().ConfigureAwait(false);
        SetState(PipelineState.Stopped, "Stopped");
        if (!_settings.KeepModelsLoaded) await UnloadModelsAsync().ConfigureAwait(false);
        Log.Info("Pipeline stopped");
    }

    public async Task UnloadModelsAsync()
    {
        if (State is PipelineState.Listening or PipelineState.Loading) return;
        if (_asr is not null) await _asr.DisposeAsync().ConfigureAwait(false);
        _mt?.Dispose();
        _asr = null;
        _mt = null;
        _asrKey = _mtKey = null;
    }

    private async Task EnsureModelsAsync(AppSettings s, CancellationToken ct)
    {
        var speech = ModelCatalog.Find(s.SpeechModelId) ?? throw new InvalidOperationException("No speech model selected.");
        var translation = ModelCatalog.Find(s.TranslationModelId) ?? throw new InvalidOperationException("No translation model selected.");
        if (!speech.IsInstalled) throw new InvalidOperationException($"Speech model \"{speech.DisplayName}\" is not downloaded yet (Models tab).");
        if (!translation.IsInstalled) throw new InvalidOperationException($"Translation model \"{translation.DisplayName}\" is not downloaded yet (Models tab).");
        if (!File.Exists(AppPaths.SileroVadModelPath)) throw new FileNotFoundException("Bundled VAD model is missing. Reinstall VoiceSync X.", AppPaths.SileroVadModelPath);

        var backend = ResolveBackend(s.Backend);
        // On CPU, encode only the utterance length instead of a padded 30 s window (~5x faster).
        // Not for large-v3-turbo: measured to hallucinate with a reduced audio context.
        int maxUtteranceMs = backend == ComputeBackend.Cpu && !speech.Id.Contains("turbo", StringComparison.Ordinal) ? s.MaxSegmentMs : 0;
        string asrKey = $"{speech.LocalPath}|{backend}|{s.GpuDevice}|{maxUtteranceMs}";
        string mtKey = $"{translation.LocalPath}|{backend}|{s.GpuDevice}";

        var asrTask = Task.CompletedTask;
        if (_asrKey != asrKey)
        {
            if (_asr is not null) await _asr.DisposeAsync().ConfigureAwait(false);
            _asr = null;
            SetState(PipelineState.Loading, $"Loading {speech.DisplayName}…");
            asrTask = WhisperRecognizer.LoadAsync(speech.LocalPath, backend, s.GpuDevice, ct, maxUtteranceMs).ContinueWith(t =>
            {
                _asr = t.Result;
                _asrKey = asrKey;
            }, ct, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        }

        var mtTask = Task.CompletedTask;
        if (_mtKey != mtKey)
        {
            _mt?.Dispose();
            _mt = null;
            SetState(PipelineState.Loading, $"Loading {translation.DisplayName}…");
            mtTask = LlmTranslator.LoadAsync(translation.LocalPath, translation.Template, backend, s.GpuDevice, ct).ContinueWith(t =>
            {
                _mt = t.Result;
                _mtKey = mtKey;
            }, ct, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        }

        await Task.WhenAll(asrTask, mtTask).ConfigureAwait(false);
        if (_asr is null || _mt is null) throw new InvalidOperationException("Model loading failed. See the log for details.");
    }

    public static ComputeBackend ResolveBackend(ComputeBackend requested)
    {
        if (requested != ComputeBackend.Auto) return requested;
        return Hardware.GpuInfo.IsVulkanAvailable() && Hardware.GpuInfo.Primary() is not null ? ComputeBackend.Vulkan : ComputeBackend.Cpu;
    }

    private async Task StartCaptureAsync(AppSettings s, CancellationToken ct)
    {
        if (s.CaptureMode == CaptureMode.SystemAudio)
        {
            var src = await WasapiAudioSource.CreateSystemLoopbackAsync(s.OutputDeviceId).ConfigureAwait(false);
            AddSource(src, s, ct);
        }
        else
        {
            if (s.SelectedApps.Count == 0) throw new InvalidOperationException("No applications selected for capture (Audio tab).");
            await RescanAppsAsync(s, ct).ConfigureAwait(false);
            _scanTask = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    try { await RescanAppsAsync(_settings, ct).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn($"App rescan: {ex.Message}"); }
                }
            }, ct);
        }
    }

    private async Task RescanAppsAsync(AppSettings s, CancellationToken ct)
    {
        var apps = AudioDevices.GetAudioApps();
        foreach (var name in s.SelectedApps)
        {
            foreach (var pid in AudioDevices.ResolveCaptureTargets(name, apps))
            {
                ct.ThrowIfCancellationRequested();
                bool known;
                lock (_gate) known = _sources.Any(w => w.Source.ProcessId == pid);
                if (known || IsDescendantOfCaptured(pid)) continue;
                try
                {
                    var src = await WasapiAudioSource.CreateProcessLoopbackAsync(pid, name).ConfigureAwait(false);
                    AddSource(src, s, ct);
                    Log.Info($"Capturing {name} (PID {pid}, {src.FormatDescription})");
                }
                catch (Exception ex)
                {
                    Log.Warn($"Cannot capture {name} (PID {pid}): {ex.Message}");
                    Notice?.Invoke($"Cannot capture {name}: {ex.GetBaseException().Message}");
                }
            }
        }
        // Drop sources whose process has exited.
        List<SourceWorker> dead;
        lock (_gate) dead = _sources.Where(w => w.Source.Kind == AudioSourceKind.ProcessLoopback && !ProcessAlive(w.Source.ProcessId)).ToList();
        foreach (var w in dead) RemoveSource(w);
        if (State == PipelineState.Listening) SetState(PipelineState.Listening, DescribeListening());
    }

    private bool IsDescendantOfCaptured(uint pid)
    {
        // Process loopback already includes the whole process tree of a captured process.
        HashSet<uint> captured;
        lock (_gate) captured = _sources.Select(s => s.Source.ProcessId).ToHashSet();
        uint current = pid;
        for (int depth = 0; depth < 8 && current != 0; depth++)
        {
            current = ProcessTree.GetParentProcessId(current);
            if (captured.Contains(current)) return true;
        }
        return false;
    }

    private static bool ProcessAlive(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return !p.HasExited;
        }
        catch
        {
            return false;
        }
    }

    private void AddSource(WasapiAudioSource source, AppSettings s, CancellationToken ct)
    {
        var vad = new SileroVad(AppPaths.SileroVadModelPath);
        var segmenter = new SpeechSegmenter(vad, new SegmenterOptions
        {
            Threshold = (float)s.VadThreshold,
            EndOfSpeechSilenceMs = s.EndOfSpeechSilenceMs,
            MaxSegmentMs = s.MaxSegmentMs,
            MinSpeechMs = s.MinSpeechMs,
        }, source.Name);
        var worker = new SourceWorker(source, vad, segmenter);
        source.SamplesAvailable += (_, samples) => worker.Channel.Writer.TryWrite(samples);
        source.Stopped += (src, ex) =>
        {
            if (ex is not null)
            {
                Log.Warn($"Capture stopped: {src.Name}: {ex.Message}");
                Notice?.Invoke($"Audio capture stopped: {ex.Message}");
            }
        };
        worker.Task = Task.Run(() => SegmentLoopAsync(worker, ct), ct);
        lock (_gate) _sources.Add(worker);
        source.Start();
    }

    private void RemoveSource(SourceWorker w)
    {
        lock (_gate) _sources.Remove(w);
        w.Channel.Writer.TryComplete();
        w.Source.Dispose();
        Log.Info($"Stopped capturing {w.Source.Name} (PID {w.Source.ProcessId})");
    }

    private async Task SegmentLoopAsync(SourceWorker w, CancellationToken ct)
    {
        try
        {
            long lastLevel = 0;
            await foreach (var chunk in w.Channel.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                w.Segmenter.Push(chunk, seg => _segments?.Writer.TryWrite(seg));
                long now = Stopwatch.GetTimestamp();
                if (Stopwatch.GetElapsedTime(lastLevel, now).TotalMilliseconds > 100)
                {
                    lastLevel = now;
                    SpeechLevel?.Invoke(w.Segmenter.LastProbability);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error($"Segmenter failed for {w.Source.Name}", ex);
        }
        finally
        {
            w.Vad.Dispose();
        }
    }

    private async Task RecognitionLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var seg in _segments!.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                var asr = _asr;
                if (asr is null) continue;
                var s = _settings;
                try
                {
                    var rec = await asr.RecognizeAsync(seg.Samples, s.SpokenLanguage, ct).ConfigureAwait(false);
                    if (rec is null) continue;
                    var text = TranscriptFilter.Clean(rec);
                    if (text is null)
                    {
                        Log.Info($"Dropped likely hallucination ({rec.Language}, p={rec.AverageProbability:0.00}, nsp={rec.NoSpeechProbability:0.00})");
                        continue;
                    }
                    if (!IsForeign(rec.Language, s))
                    {
                        Log.Info($"Skipped non-foreign speech ({rec.Language}, {rec.Elapsed.TotalMilliseconds:0} ms)");
                        continue;
                    }
                    _transcripts!.Writer.TryWrite((seg, rec, text));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    Log.Error("Recognition failed", ex);
                    Notice?.Invoke($"Speech recognition error: {ex.Message}");
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public static bool IsForeign(string language, AppSettings s)
    {
        if (string.IsNullOrEmpty(language) || language == "auto") return true;
        if (Languages.SameLanguage(language, s.TargetLanguage)) return false;
        return !s.IgnoredLanguages.Any(l => Languages.SameLanguage(l, language));
    }

    private async Task TranslationLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var (seg, rec, text) in _transcripts!.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                var mt = _mt;
                if (mt is null) continue;
                var s = _settings;
                try
                {
                    var result = await mt.TranslateAsync(text, rec.Language, s.TargetLanguage, ct).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(result.Text)) continue;
                    var subtitle = new Subtitle(
                        Interlocked.Increment(ref _nextId),
                        result.Text,
                        text,
                        rec.Language,
                        s.TargetLanguage,
                        seg.SourceName,
                        seg.Duration,
                        rec.Elapsed,
                        result.Elapsed,
                        Stopwatch.GetElapsedTime(seg.CapturedEndTimestamp),
                        DateTimeOffset.Now);
                    Log.Info($"Subtitle #{subtitle.Id}: {rec.Language}->{s.TargetLanguage}, speech {seg.Duration.TotalSeconds:0.0}s, asr {rec.Elapsed.TotalMilliseconds:0} ms, mt {result.Elapsed.TotalMilliseconds:0} ms ({result.Tokens} tok), total {subtitle.Latency.TotalMilliseconds:0} ms");
                    SubtitleReady?.Invoke(subtitle);
                    if (s.SaveTranscripts) TranscriptWriter.Append(subtitle);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    Notice?.Invoke($"Translation error: {ex.Message}");
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private void StartMicrophoneMonitor(AppSettings s, CancellationToken ct)
    {
        try
        {
            _micVad = new SileroVad(AppPaths.SileroVadModelPath);
            _mic = WasapiAudioSource.CreateMicrophone(s.MicrophoneDeviceId);
            _micChannel = Channel.CreateUnbounded<float[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
            _mic.SamplesAvailable += (_, samples) => _micChannel.Writer.TryWrite(samples);
            var vad = _micVad;
            var channel = _micChannel;
            _micTask = Task.Run(async () =>
            {
                var frame = new float[vad.FrameSize];
                int fill = 0, run = 0;
                long lastFire = 0;
                try
                {
                    await foreach (var chunk in channel.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                    {
                        foreach (var x in chunk)
                        {
                            frame[fill++] = x;
                            if (fill < frame.Length) continue;
                            fill = 0;
                            float p = vad.Process(frame);
                            run = p >= _settings.MicSpeechThreshold ? run + 1 : 0;
                            // ~200 ms of continuous speech on the microphone = the user is replying.
                            if (run >= 6 && Stopwatch.GetElapsedTime(lastFire).TotalMilliseconds > 800)
                            {
                                lastFire = Stopwatch.GetTimestamp();
                                UserSpeaking?.Invoke();
                            }
                        }
                    }
                }
                catch (OperationCanceledException) { }
            }, ct);
            _mic.Start();
            Log.Info($"Microphone monitor on {_mic.Name}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Microphone monitor unavailable: {ex.Message}");
            Notice?.Invoke("Microphone not available — auto-hide on reply is disabled for this session.");
            _mic?.Dispose();
            _mic = null;
        }
    }

    private string DescribeListening()
    {
        int n;
        lock (_gate) n = _sources.Count;
        var s = _settings;
        string what = s.CaptureMode == CaptureMode.SystemAudio
            ? "system audio"
            : n == 0 ? $"waiting for {string.Join(", ", s.SelectedApps)}" : $"{n} app stream{(n == 1 ? "" : "s")}";
        return $"Listening to {what}";
    }

    private async Task StopInternalAsync()
    {
        var cts = _cts;
        _cts = null;
        List<SourceWorker> workers;
        lock (_gate)
        {
            workers = _sources.ToList();
            _sources.Clear();
        }
        foreach (var w in workers)
        {
            w.Source.Dispose();
            w.Channel.Writer.TryComplete();
        }
        _mic?.Dispose();
        _mic = null;
        _micChannel?.Writer.TryComplete();
        try { cts?.Cancel(); } catch { /* ignore */ }

        var pending = new List<Task>();
        foreach (var t in new[] { _asrTask, _mtTask, _scanTask, _micTask }) if (t is not null) pending.Add(t);
        pending.AddRange(workers.Where(w => w.Task is not null).Select(w => w.Task!));
        try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
        catch { /* cancelled tasks or timeout: nothing else to do */ }

        _micVad?.Dispose();
        _micVad = null;
        _asrTask = _mtTask = _scanTask = _micTask = null;
        cts?.Dispose();
    }

    private void SetState(PipelineState state, string text)
    {
        State = state;
        StatusText = text;
        StateChanged?.Invoke(state, text);
    }

    public async ValueTask DisposeAsync()
    {
        await StopInternalAsync().ConfigureAwait(false);
        State = PipelineState.Stopped;
        await UnloadModelsAsync().ConfigureAwait(false);
    }

    private sealed class SourceWorker(WasapiAudioSource source, SileroVad vad, SpeechSegmenter segmenter)
    {
        public WasapiAudioSource Source { get; } = source;
        public SileroVad Vad { get; } = vad;
        public SpeechSegmenter Segmenter { get; } = segmenter;
        public Channel<float[]> Channel { get; } = System.Threading.Channels.Channel.CreateUnbounded<float[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        public Task? Task { get; set; }
    }
}
