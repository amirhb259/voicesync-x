using System.Diagnostics;
using System.Threading.Channels;
using NAudio.CoreAudioApi;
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
/// while the previous one is being translated. Start/Stop/Restart are serialised.
/// </summary>
public sealed class TranslationPipeline : IAsyncDisposable
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly object _gate = new();
    private readonly List<SourceWorker> _sources = new();
    private readonly HashSet<uint> _failedPids = new();
    private readonly Dictionary<string, DateTime> _recentNotices = new();
    private WhisperRecognizer? _asr;
    private LlmTranslator? _mt;
    private string? _asrKey, _mtKey;
    private volatile AppSettings _settings = new();
    private CancellationTokenSource? _cts;
    private Channel<SpeechSegment>? _segments;
    private Channel<(SpeechSegment Segment, Recognition Rec, string Text)>? _transcripts;
    private Task? _asrTask, _mtTask, _scanTask;
    private MicrophoneMonitor? _mic;
    private MMDeviceEnumerator? _deviceEnumerator;
    private MMDeviceNotificationClient? _deviceNotifications;
    private int _deviceChangeVersion;
    private long _nextId;
    // Last utterance per source, used as prompt context only when the next one continues it.
    private readonly Dictionary<string, (DateTime EndUtc, string Language, string Text, bool ForcedCut)> _context = new();
    private static readonly TimeSpan ContinuationGap = TimeSpan.FromMilliseconds(600);

    public event Action<Subtitle>? SubtitleReady;
    public event Action<PipelineState, string>? StateChanged;
    public event Action? UserSpeaking;
    public event Action<string>? Notice;
    /// <summary>Speech probability (0..1) of the most recent frame, for a level indicator.</summary>
    public event Action<float>? SpeechLevel;

    public PipelineState State { get; private set; } = PipelineState.Stopped;
    public string StatusText { get; private set; } = "Bereit";
    public string? SpeechRuntime => _asr?.RuntimeDescription;
    public string? TranslationRuntime => _mt?.Backend;

    public IReadOnlyList<string> ActiveSources
    {
        get { lock (_gate) return _sources.Select(s => s.Source.Name).ToList(); }
    }

    /// <summary>Applies settings that can change while running (target language, filters …).</summary>
    public void UpdateLiveSettings(AppSettings settings) => _settings = settings;

    public async Task StartAsync(AppSettings settings, CancellationToken ct = default)
    {
        await _lifecycle.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (State == PipelineState.Listening) return;
            await StartCoreAsync(settings, ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopInternalAsync().ConfigureAwait(false);
            SetState(PipelineState.Stopped, "Beendet");
            if (!_settings.KeepModelsLoaded) await UnloadModelsCoreAsync().ConfigureAwait(false);
            Log.Info("Pipeline stopped");
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    /// <summary>Restarts capture with new settings; loaded models are kept (or swapped only if changed).</summary>
    public async Task RestartAsync(AppSettings settings, CancellationToken ct = default)
    {
        await _lifecycle.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await StopInternalAsync().ConfigureAwait(false);
            State = PipelineState.Stopped;
            await StartCoreAsync(settings, ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task UnloadModelsAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (State is PipelineState.Listening or PipelineState.Loading) return;
            await UnloadModelsCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private async Task StartCoreAsync(AppSettings settings, CancellationToken ct)
    {
        _settings = settings;
        lock (_gate)
        {
            _failedPids.Clear();
            _recentNotices.Clear();
            _context.Clear(); // conversation context never outlives a session
        }
        try
        {
            SetState(PipelineState.Loading, "Modelle werden geladen …");
            await EnsureModelsAsync(settings, ct).ConfigureAwait(false);

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _segments = Channel.CreateBounded<SpeechSegment>(
                new BoundedChannelOptions(6) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
                dropped => Log.Warn($"Recognition backlog: dropped a {dropped.Duration.TotalSeconds:0.0}s segment"));
            _transcripts = Channel.CreateBounded<(SpeechSegment, Recognition, string)>(
                new BoundedChannelOptions(6) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true },
                _ => Log.Warn("Translation backlog: dropped a transcript"));

            _asrTask = Task.Run(() => RecognitionLoopAsync(token), token);
            _mtTask = Task.Run(() => TranslationLoopAsync(token), token);

            await StartCaptureAsync(settings, token).ConfigureAwait(false);
            WatchDeviceChanges(token);
            if (settings.HideOnMicSpeech) StartMicrophone(settings, token);

            SetState(PipelineState.Listening, DescribeListening());
            Log.Info($"Pipeline started: {StatusText}; target {settings.TargetLanguage}");
        }
        catch (Exception ex)
        {
            Log.Error("Pipeline start failed", ex);
            await StopInternalAsync().ConfigureAwait(false);
            SetState(PipelineState.Error, UserMessages.Describe(ex));
            throw;
        }
    }

    private async Task EnsureModelsAsync(AppSettings s, CancellationToken ct)
    {
        var speech = ModelCatalog.Find(s.SpeechModelId) ?? throw new InvalidOperationException("Kein Spracherkennungsmodell ausgewählt.");
        var translation = ModelCatalog.Find(s.TranslationModelId) ?? throw new InvalidOperationException("Kein Übersetzungsmodell ausgewählt.");
        if (!speech.IsInstalled) throw new InvalidOperationException($"Das Spracherkennungsmodell „{speech.DisplayName}“ ist noch nicht heruntergeladen (Reiter „Modelle“).");
        if (!translation.IsInstalled) throw new InvalidOperationException($"Das Übersetzungsmodell „{translation.DisplayName}“ ist noch nicht heruntergeladen (Reiter „Modelle“).");
        if (!File.Exists(AppPaths.SileroVadModelPath)) throw new FileNotFoundException("Eine Programmdatei (Sprachaktivitätserkennung) fehlt. Bitte VoiceSync X neu installieren.", AppPaths.SileroVadModelPath);

        var backend = ResolveBackend(s.Backend);
        // On CPU, encode only the utterance length instead of a padded 30 s window (~5x faster).
        // Not for large-v3-turbo: measured to hallucinate with a reduced audio context.
        int maxUtteranceMs = backend == ComputeBackend.Cpu && !speech.Id.Contains("turbo", StringComparison.Ordinal) ? s.MaxSegmentMs : 0;
        string asrKey = $"{speech.LocalPath}|{backend}|{s.GpuDevice}|{maxUtteranceMs}";
        string mtKey = $"{translation.LocalPath}|{backend}|{s.GpuDevice}";

        Task<WhisperRecognizer>? asrLoad = null;
        Task<LlmTranslator>? mtLoad = null;
        if (_asrKey != asrKey || _asr is null)
        {
            if (_asr is not null) await _asr.DisposeAsync().ConfigureAwait(false);
            _asr = null;
            _asrKey = null;
            asrLoad = WhisperRecognizer.LoadAsync(speech.LocalPath, backend, s.GpuDevice, ct, maxUtteranceMs);
        }
        if (_mtKey != mtKey || _mt is null)
        {
            _mt?.Dispose();
            _mt = null;
            _mtKey = null;
            mtLoad = LlmTranslator.LoadAsync(translation.LocalPath, translation.Template, backend, s.GpuDevice, ct);
        }

        Exception? asrError = null, mtError = null;
        try
        {
            if (asrLoad is not null) { _asr = await asrLoad.ConfigureAwait(false); _asrKey = asrKey; }
        }
        catch (Exception ex) { asrError = ex; }
        try
        {
            if (mtLoad is not null) { _mt = await mtLoad.ConfigureAwait(false); _mtKey = mtKey; }
        }
        catch (Exception ex) { mtError = ex; }

        ct.ThrowIfCancellationRequested();
        if (asrError is not null)
            throw new InvalidOperationException($"Das Spracherkennungsmodell konnte nicht geladen werden ({Short(asrError)}). Ist die Datei beschädigt, im Reiter „Modelle“ löschen und neu herunterladen.", asrError);
        if (mtError is not null)
            throw new InvalidOperationException($"Das Übersetzungsmodell konnte nicht geladen werden ({Short(mtError)}). Bei zu wenig Grafikspeicher das kleinere Modell wählen oder „Nur Prozessor“ einstellen.", mtError);
    }

    private static string Short(Exception ex)
    {
        var msg = UserMessages.Describe(ex);
        return msg.Length > 140 ? msg[..140] + "…" : msg;
    }

    public static ComputeBackend ResolveBackend(ComputeBackend requested)
    {
        if (requested != ComputeBackend.Auto) return requested;
        return Hardware.GpuInfo.IsVulkanAvailable() && Hardware.GpuInfo.Primary() is not null ? ComputeBackend.Vulkan : ComputeBackend.Cpu;
    }

    // ------------------------------------------------------------------ capture

    private async Task StartCaptureAsync(AppSettings s, CancellationToken ct)
    {
        if (s.CaptureMode == CaptureMode.SystemAudio)
        {
            await AddSystemSourceAsync(s, ct).ConfigureAwait(false);
            return;
        }

        if (s.SelectedApps.Count == 0) throw new InvalidOperationException("Es sind keine Apps für die Aufnahme ausgewählt (Reiter „Audio“).");
        await RescanAppsAsync(ct).ConfigureAwait(false);
        _scanTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
            try
            {
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    try { await RescanAppsAsync(ct).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn($"App rescan: {ex.Message}"); }
                }
            }
            catch (OperationCanceledException) { }
        }, ct);
    }

    private async Task AddSystemSourceAsync(AppSettings s, CancellationToken ct)
    {
        WasapiAudioSource source;
        try
        {
            source = await WasapiAudioSource.CreateSystemLoopbackAsync(s.OutputDeviceId).ConfigureAwait(false);
        }
        catch (Exception ex) when (s.OutputDeviceId is not null)
        {
            // The saved device is gone (unplugged, renamed): fall back to the Windows default.
            Log.Warn($"Saved output device unavailable ({ex.Message}); using default");
            RaiseNotice("Das gewählte Ausgabegerät ist nicht verfügbar. Es wird die Windows-Standardausgabe verwendet.");
            source = await WasapiAudioSource.CreateSystemLoopbackAsync(null).ConfigureAwait(false);
        }
        AddSource(source, s, ct);
    }

    private async Task RescanAppsAsync(CancellationToken ct)
    {
        var s = _settings;
        var apps = AudioDevices.GetAudioApps();
        foreach (var name in s.SelectedApps)
        {
            var (pids, fromSessions) = AudioDevices.ResolveCaptureTargets(name, apps);
            if (fromSessions)
            {
                // Processes that own an audio session are the reliable source (e.g. Discord's voice
                // process started during a call). Whether a tree capture of an ancestor includes audio
                // of descendants started later is not guaranteed, so replace such fallback captures.
                List<SourceWorker> fallback;
                lock (_gate) fallback = _sources.Where(w => w.IsFallbackRoot && w.AppName.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var f in fallback) RemoveSource(f);
            }
            foreach (var pid in pids)
            {
                ct.ThrowIfCancellationRequested();
                bool skip;
                lock (_gate) skip = _failedPids.Contains(pid) || _sources.Any(w => w.Source.ProcessId == pid);
                if (skip || (!fromSessions && IsDescendantOfCaptured(pid))) continue;
                try
                {
                    var src = await WasapiAudioSource.CreateProcessLoopbackAsync(pid, name).ConfigureAwait(false);
                    if (AddSource(src, s, ct, appName: name, isFallbackRoot: !fromSessions))
                        Log.Info($"Capturing {name} (PID {pid}, {(fromSessions ? "audio session" : "process tree")}, {src.FormatDescription})");
                }
                catch (Exception ex)
                {
                    lock (_gate) _failedPids.Add(pid); // do not retry (and re-notify) every 3 s
                    Log.Warn($"Cannot capture {name} (PID {pid}): {ex.GetBaseException().Message}");
                    RaiseNotice($"Der Ton von „{name}“ kann nicht aufgenommen werden.");
                }
            }
        }

        List<SourceWorker> dead;
        lock (_gate) dead = _sources.Where(w => w.Source.Kind == AudioSourceKind.ProcessLoopback && !ProcessAlive(w.Source.ProcessId)).ToList();
        foreach (var w in dead) RemoveSource(w);
        if (State == PipelineState.Listening && !ct.IsCancellationRequested) SetState(PipelineState.Listening, DescribeListening());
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

    /// <summary>Registers and starts a source. Returns false (and disposes it) if the pipeline is stopping.</summary>
    private bool AddSource(WasapiAudioSource source, AppSettings s, CancellationToken ct, string appName = "", bool isFallbackRoot = false)
    {
        var vad = new SileroVad(AppPaths.SileroVadModelPath);
        var segmenter = new SpeechSegmenter(vad, new SegmenterOptions
        {
            Threshold = (float)s.VadThreshold,
            EndOfSpeechSilenceMs = s.EndOfSpeechSilenceMs,
            MaxSegmentMs = s.MaxSegmentMs,
            MinSpeechMs = s.MinSpeechMs,
        }, source.Kind == AudioSourceKind.ProcessLoopback ? $"{source.Name} #{source.ProcessId}" : "Systemton");
        var worker = new SourceWorker(source, vad, segmenter) { AppName = appName, IsFallbackRoot = isFallbackRoot };

        lock (_gate)
        {
            if (ct.IsCancellationRequested)
            {
                source.Dispose();
                vad.Dispose();
                return false;
            }
            _sources.Add(worker);
        }

        source.SamplesAvailable += (_, samples) => worker.Channel.Writer.TryWrite(samples);
        source.Stopped += (src, ex) =>
        {
            if (ex is null || ct.IsCancellationRequested) return;
            Log.Warn($"Capture stopped unexpectedly: {src.Name}: {ex.Message}");
            _ = RecoverSourceAsync(worker, ct);
        };
        worker.Task = Task.Run(() => SegmentLoopAsync(worker, ct), CancellationToken.None);
        source.Start();
        return true;
    }

    private void RemoveSource(SourceWorker w)
    {
        lock (_gate)
        {
            if (!_sources.Remove(w)) return;
        }
        w.Source.Dispose();
        w.Channel.Writer.TryComplete();
        Log.Info($"Stopped capturing {w.Source.Name} (PID {w.Source.ProcessId})");
    }

    /// <summary>A device was unplugged or reset: reconnect after a short pause.</summary>
    private async Task RecoverSourceAsync(SourceWorker w, CancellationToken ct)
    {
        RemoveSource(w);
        try
        {
            await Task.Delay(1500, ct).ConfigureAwait(false);
            if (w.Source.Kind == AudioSourceKind.SystemLoopback)
            {
                RaiseNotice("Das Audiogerät wurde gewechselt oder getrennt. Die Aufnahme wurde neu verbunden.");
                await AddSystemSourceAsync(_settings, ct).ConfigureAwait(false);
            }
            // Process sources are picked up again by the periodic rescan if the app still runs.
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error("Audio reconnect failed", ex);
            RaiseNotice("Die Audioaufnahme konnte nicht neu verbunden werden. Bitte die Übersetzung neu starten.");
        }
    }

    /// <summary>Follows changes of the Windows default playback/recording device.</summary>
    private void WatchDeviceChanges(CancellationToken ct)
    {
        try
        {
            _deviceEnumerator = new MMDeviceEnumerator();
            _deviceNotifications = _deviceEnumerator.CreateNotificationClient(false);
            _deviceNotifications.DefaultDeviceChanged += (sender, e) =>
            {
                if (ct.IsCancellationRequested) return;
                var s = _settings;
                bool render = e.Flow == DataFlow.Render && e.Role == Role.Multimedia && s.CaptureMode == CaptureMode.SystemAudio && s.OutputDeviceId is null;
                bool capture = e.Flow == DataFlow.Capture && e.Role == Role.Communications && s.HideOnMicSpeech && s.MicrophoneDeviceId is null;
                if (!render && !capture) return;
                int version = Interlocked.Increment(ref _deviceChangeVersion);
                // Called on an audio-system thread holding a lock: do the work elsewhere, debounced.
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(600, ct).ConfigureAwait(false);
                        if (version != Volatile.Read(ref _deviceChangeVersion)) return;
                        if (render)
                        {
                            List<SourceWorker> old;
                            lock (_gate) old = _sources.Where(x => x.Source.Kind == AudioSourceKind.SystemLoopback).ToList();
                            foreach (var o in old) RemoveSource(o);
                            await AddSystemSourceAsync(_settings, ct).ConfigureAwait(false);
                            if (!ct.IsCancellationRequested) SetState(PipelineState.Listening, DescribeListening());
                            Log.Info("Default playback device changed; capture moved");
                        }
                        if (capture) _mic?.Restart(_settings);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { Log.Error("Device switch failed", ex); }
                }, CancellationToken.None);
            };
        }
        catch (Exception ex)
        {
            Log.Warn($"Device notifications unavailable: {ex.Message}");
        }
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

    // ------------------------------------------------------------------ recognition & translation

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
                    if (IsCrossSourceDuplicate(seg.SourceName, text))
                    {
                        Log.Info("Dropped duplicate of the same speech captured through another process");
                        continue;
                    }
                    _transcripts!.Writer.TryWrite((seg, rec, text));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    Log.Error("Recognition failed", ex);
                    RaiseNotice("Bei der Spracherkennung ist ein Fehler aufgetreten. Details stehen im Diagnoseprotokoll.");
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    // Recognition loop only (single thread): recent texts per source, to drop the same speech
    // captured twice (e.g. through a parent and a child process of the same app).
    private readonly List<(string Norm, string Source, long At)> _recentTexts = new();

    private bool IsCrossSourceDuplicate(string source, string text)
    {
        var norm = TranscriptFilter.Normalize(text);
        long now = Stopwatch.GetTimestamp();
        _recentTexts.RemoveAll(r => Stopwatch.GetElapsedTime(r.At, now) > TimeSpan.FromSeconds(3));
        bool duplicate = _recentTexts.Any(r => r.Source != source && r.Norm == norm);
        _recentTexts.Add((norm, source, now));
        return duplicate;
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
                    var context = TakeContext(seg, rec.Language);
                    var result = await mt.TranslateAsync(text, rec.Language, s.TargetLanguage, ct, context).ConfigureAwait(false);
                    RememberContext(seg, rec.Language, text);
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
                    Log.Error("Translation failed", ex);
                    RaiseNotice("Bei der Übersetzung ist ein Fehler aufgetreten. Details stehen im Diagnoseprotokoll.");
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// The previous utterance of the same source, but only if this one continues it (it was cut at
    /// the length limit, or the pause between them was very short). Measured: context fixes split
    /// sentences but slightly hurts independent ones, so it is not used for those.
    /// </summary>
    private IReadOnlyList<string> TakeContext(SpeechSegment seg, string language)
    {
        if (!_context.TryGetValue(seg.SourceName, out var prev) || prev.Language != language) return [];
        var start = SegmentEndUtc(seg) - seg.Duration;
        return prev.ForcedCut || start - prev.EndUtc < ContinuationGap ? [prev.Text] : [];
    }

    private void RememberContext(SpeechSegment seg, string language, string text) =>
        _context[seg.SourceName] = (SegmentEndUtc(seg), language, text, seg.WasForcedCut);

    private static DateTime SegmentEndUtc(SpeechSegment seg) => DateTime.UtcNow - Stopwatch.GetElapsedTime(seg.CapturedEndTimestamp);

    // ------------------------------------------------------------------ microphone

    private void StartMicrophone(AppSettings s, CancellationToken ct)
    {
        try
        {
            _mic = new MicrophoneMonitor(() => _settings.MicSpeechThreshold, () => UserSpeaking?.Invoke(), ct);
            _mic.Restart(s);
        }
        catch (Exception ex)
        {
            Log.Warn($"Microphone monitor unavailable: {ex.Message}");
            RaiseNotice("Kein Mikrofon verfügbar – automatisches Ausblenden beim Sprechen ist in dieser Sitzung aus.");
            _mic?.Dispose();
            _mic = null;
        }
    }

    // ------------------------------------------------------------------ helpers

    private string DescribeListening()
    {
        int n;
        lock (_gate) n = _sources.Count;
        var s = _settings;
        return s.CaptureMode == CaptureMode.SystemAudio
            ? "Hört zu · Systemton"
            : n == 0
                ? $"Wartet auf {string.Join(", ", s.SelectedApps)}"
                : $"Hört zu · {n} {(n == 1 ? "App" : "Apps")}";
    }

    /// <summary>Shows a notice at most once per minute per text.</summary>
    private void RaiseNotice(string message)
    {
        lock (_gate)
        {
            if (_recentNotices.TryGetValue(message, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(1)) return;
            _recentNotices[message] = DateTime.UtcNow;
        }
        Notice?.Invoke(message);
    }

    private async Task StopInternalAsync()
    {
        var cts = _cts;
        _cts = null;
        try { cts?.Cancel(); } catch { /* ignore */ }

        _deviceNotifications?.Dispose();
        _deviceNotifications = null;
        _deviceEnumerator?.Dispose();
        _deviceEnumerator = null;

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
        _segments?.Writer.TryComplete();
        _transcripts?.Writer.TryComplete();

        var pending = new List<Task>();
        foreach (var t in new[] { _asrTask, _mtTask, _scanTask }) if (t is not null) pending.Add(t);
        pending.AddRange(workers.Where(w => w.Task is not null).Select(w => w.Task!));
        try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
        catch { /* cancelled tasks or timeout */ }

        _asrTask = _mtTask = _scanTask = null;
        cts?.Dispose();
    }

    private async Task UnloadModelsCoreAsync()
    {
        if (_asr is not null) await _asr.DisposeAsync().ConfigureAwait(false);
        _mt?.Dispose();
        _asr = null;
        _mt = null;
        _asrKey = _mtKey = null;
    }

    private void SetState(PipelineState state, string text)
    {
        State = state;
        StatusText = text;
        StateChanged?.Invoke(state, text);
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopInternalAsync().ConfigureAwait(false);
            State = PipelineState.Stopped;
            await UnloadModelsCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private sealed class SourceWorker(WasapiAudioSource source, SileroVad vad, SpeechSegmenter segmenter)
    {
        public WasapiAudioSource Source { get; } = source;
        public SileroVad Vad { get; } = vad;
        public SpeechSegmenter Segmenter { get; } = segmenter;

        // Bounded: if processing ever stalls, old audio is dropped instead of growing memory.
        public Channel<float[]> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<float[]>(
            new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true });

        public Task? Task { get; set; }
        public string AppName { get; init; } = "";
        /// <summary>Captured as a process tree because no process of the app had an audio session yet.</summary>
        public bool IsFallbackRoot { get; init; }
    }
}
