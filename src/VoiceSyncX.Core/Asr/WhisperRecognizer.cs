using System.Diagnostics;
using System.Text;
using VoiceSyncX.Core.Settings;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace VoiceSyncX.Core.Asr;

public sealed record Recognition(
    string Text,
    string Language,
    float LanguageProbability,
    float AverageProbability,
    float NoSpeechProbability,
    TimeSpan Elapsed);

/// <summary>whisper.cpp (via Whisper.net) speech recognition with automatic language identification.</summary>
public sealed class WhisperRecognizer : IAsyncDisposable
{
    private static readonly object RuntimeGate = new();
    private static bool _runtimeConfigured;

    private readonly WhisperFactory _factory;
    private readonly WhisperProcessor _processor;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string _currentLanguage = "auto";

    private WhisperRecognizer(string modelPath, WhisperFactory factory, WhisperProcessor processor, string runtime)
    {
        ModelPath = modelPath;
        _factory = factory;
        _processor = processor;
        RuntimeDescription = runtime;
    }

    public string ModelPath { get; }

    /// <summary>The native runtime actually loaded (e.g. "Vulkan" or "Cpu").</summary>
    public string RuntimeDescription { get; }

    /// <summary>
    /// Selects the native backend order. Must run before the first model is loaded; whisper.cpp's
    /// native library can only be loaded once per process.
    /// </summary>
    public static void ConfigureRuntime(ComputeBackend backend)
    {
        lock (RuntimeGate)
        {
            if (_runtimeConfigured) return;
            RuntimeOptions.RuntimeLibraryOrder = backend == ComputeBackend.Cpu
                ? new List<RuntimeLibrary> { RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx }
                : new List<RuntimeLibrary> { RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx };
            _runtimeConfigured = true;
        }
    }

    /// <param name="maxUtteranceMs">
    /// When &gt; 0, the encoder only processes the utterance length instead of Whisper's padded 30 s
    /// window (audio_ctx). Used on CPU, where it cuts recognition time several-fold.
    /// </param>
    public static Task<WhisperRecognizer> LoadAsync(string modelPath, ComputeBackend backend, int gpuDevice, CancellationToken ct = default, int maxUtteranceMs = 0) =>
        Task.Run(() =>
        {
            ConfigureRuntime(backend);
            var sw = Stopwatch.StartNew();
            var factory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions
            {
                UseGpu = backend != ComputeBackend.Cpu,
                GpuDevice = Math.Max(0, gpuDevice),
                UseFlashAttention = true,
            });

            int threads = Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
            WhisperProcessor processor;
            try
            {
            processor = factory.CreateBuilder()
                .WithLanguage("auto")
                .WithThreads(threads)
                .WithNoContext()          // each utterance is independent: no hallucinated carry-over
                .WithSingleSegment()      // utterances are short; avoid timestamp splitting
                .WithTemperature(0f)
                .WithTemperatureInc(0.2f) // fallback decoding if the greedy result looks degenerate
                .WithEntropyThreshold(2.4f)
                .WithLogProbThreshold(-1.0f)
                .WithNoSpeechThreshold(0.6f)
                .WithProbabilities()
                .WithAudioContextSize(AudioContextFor(maxUtteranceMs))
                .Build();
            }
            catch
            {
                factory.Dispose();
                throw;
            }

            var runtime = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
            Log.Info($"Whisper model loaded in {sw.ElapsedMilliseconds} ms ({Path.GetFileName(modelPath)}, runtime {runtime})");
            var recognizer = new WhisperRecognizer(modelPath, factory, processor, runtime);
            // Warm-up: the first decode builds GPU pipelines (~1 s); pay that during loading instead
            // of on the user's first sentence.
            try { recognizer.RecognizeAsync(new float[16000 * 2], "en", ct).GetAwaiter().GetResult(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn($"Whisper warm-up failed: {ex.Message}"); }
            return recognizer;
        }, ct);

    /// <summary>Whisper encoder frames (50 per second) for utterances up to <paramref name="maxUtteranceMs"/>; 0 = full 30 s.</summary>
    public static int AudioContextFor(int maxUtteranceMs)
    {
        if (maxUtteranceMs <= 0) return 0;
        int frames = (int)Math.Ceiling((maxUtteranceMs / 1000.0 + 1.0) * 50);
        frames = (frames + 63) / 64 * 64;
        return frames >= 1500 ? 0 : Math.Max(256, frames);
    }

    /// <summary>
    /// Recognises one utterance. <paramref name="forcedLanguage"/> is "auto" or an ISO code.
    /// </summary>
    public async Task<Recognition?> RecognizeAsync(float[] samples, string forcedLanguage, CancellationToken ct)
    {
        // whisper.cpp needs >= 1 s of input for reliable decoding; pad short utterances with silence.
        const int minSamples = 16000 + 1600;
        if (samples.Length < minSamples)
        {
            var padded = new float[minSamples];
            Array.Copy(samples, 0, padded, (minSamples - samples.Length) / 2, samples.Length);
            samples = padded;
        }

        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var sw = Stopwatch.StartNew();
            string language = string.IsNullOrWhiteSpace(forcedLanguage) ? "auto" : forcedLanguage;
            float langProb = 1f;

            if (language == "auto")
            {
                // Explicit language ID gives us a confidence value as well.
                var (lang, prob) = _processor.DetectLanguageWithProbability(samples);
                if (!string.IsNullOrEmpty(lang))
                {
                    language = lang;
                    langProb = prob;
                }
            }

            if (!string.Equals(_currentLanguage, language, StringComparison.Ordinal))
            {
                _processor.ChangeLanguage(language);
                _currentLanguage = language;
            }

            var text = new StringBuilder();
            float probSum = 0, noSpeech = 0;
            int count = 0;
            string? detected = null;
            await foreach (var segment in _processor.ProcessAsync(samples, ct).ConfigureAwait(false))
            {
                text.Append(segment.Text);
                probSum += segment.Probability;
                noSpeech = Math.Max(noSpeech, segment.NoSpeechProbability);
                detected ??= segment.Language;
                count++;
            }

            var result = text.ToString().Trim();
            if (result.Length == 0) return null;
            return new Recognition(
                result,
                language == "auto" ? detected ?? "auto" : language,
                langProb,
                count == 0 ? 0 : probSum / count,
                noSpeech,
                sw.Elapsed);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            await _processor.DisposeAsync().ConfigureAwait(false);
            _factory.Dispose();
        }
        finally
        {
            _lock.Release();
        }
    }
}
