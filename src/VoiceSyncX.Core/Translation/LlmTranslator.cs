using System.Diagnostics;
using System.Text;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using VoiceSyncX.Core.Settings;

namespace VoiceSyncX.Core.Translation;

public sealed record TranslationResult(string Text, TimeSpan Elapsed, int Tokens);

/// <summary>Local LLM translation through llama.cpp (LLamaSharp) on Vulkan or CPU.</summary>
public sealed class LlmTranslator : IDisposable
{
    private static readonly object NativeGate = new();
    private static bool _nativeConfigured;

    private readonly LLamaWeights _weights;
    private readonly ModelParams _params;
    private readonly PromptTemplate _template;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private StatelessExecutor _executor;

    private LlmTranslator(LLamaWeights weights, ModelParams parameters, PromptTemplate template, string backend)
    {
        _weights = weights;
        _params = parameters;
        _template = template;
        Backend = backend;
        _executor = new StatelessExecutor(_weights, _params) { ApplyTemplate = false };
    }

    public string Backend { get; }

    /// <summary>Selects llama.cpp's native backend. Effective only before the first model load.</summary>
    public static void ConfigureNative(ComputeBackend backend)
    {
        lock (NativeGate)
        {
            if (_nativeConfigured || NativeLibraryConfig.LLama.LibraryHasLoaded) return;
            NativeLibraryConfig.All
                .WithVulkan(backend != ComputeBackend.Cpu)
                .WithCuda(false)
                .WithAutoFallback(true)
                .WithLogCallback((level, message) =>
                {
                    var text = message.Trim();
                    // Only real warnings/errors; llama.cpp also streams progress dots ("Continue" level).
                    if ((level == LLamaLogLevel.Warning || level == LLamaLogLevel.Error) && text.Length > 1)
                        Log.Warn($"llama.cpp: {text}");
                });
            _nativeConfigured = true;
        }
    }

    public static Task<LlmTranslator> LoadAsync(string modelPath, PromptTemplate template, ComputeBackend backend, int gpuDevice, CancellationToken ct = default) =>
        Task.Run(async () =>
        {
            ConfigureNative(backend);
            var sw = Stopwatch.StartNew();
            var p = new ModelParams(modelPath)
            {
                ContextSize = 1536,
                GpuLayerCount = backend == ComputeBackend.Cpu ? 0 : 999,
                MainGpu = Math.Max(0, gpuDevice),
                BatchSize = 512,
                UBatchSize = 512,
                Threads = Math.Clamp(Environment.ProcessorCount / 2, 2, 8),
                FlashAttention = backend != ComputeBackend.Cpu,
            };
            var weights = await LLamaWeights.LoadFromFileAsync(p, ct, null).ConfigureAwait(false);
            var lib = NativeApi.GetLoadedNativeLibrary(NativeLibraryName.LLama);
            string backendName = lib?.Metadata?.ToString() ?? (backend == ComputeBackend.Cpu ? "CPU" : "Vulkan");
            Log.Info($"Translation model loaded in {sw.ElapsedMilliseconds} ms ({Path.GetFileName(modelPath)}, {backendName})");
            LlmTranslator translator;
            try { translator = new LlmTranslator(weights, p, template, backendName); }
            catch { weights.Dispose(); throw; }
            // Warm-up: first inference compiles Vulkan pipelines; do it before the user needs it.
            try { await translator.TranslateAsync("Hello, can you hear me?", "en", "de", ct).ConfigureAwait(false); }
            catch (Exception ex) { Log.Warn($"Translator warm-up failed: {ex.Message}"); }
            return translator;
        }, ct);

    public async Task<TranslationResult> TranslateAsync(string text, string sourceLanguage, string targetLanguage, CancellationToken ct, IReadOnlyList<string>? context = null)
    {
        var prompt = TranslationPrompt.Build(_template, text, sourceLanguage, targetLanguage, context);
        using var sampling = new DefaultSamplingPipeline
        {
            Temperature = 0.2f,
            TopK = 20,
            TopP = 0.9f,
            MinP = 0.05f,
            RepeatPenalty = 1.05f,
            Seed = 42,
        };
        var inference = new InferenceParams
        {
            MaxTokens = Math.Clamp(text.Length * 2 + 48, 64, 512),
            AntiPrompts = new[] { TranslationPrompt.EndOfTurn, "<|im_start|>" },
            SamplingPipeline = sampling,
        };

        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var sw = Stopwatch.StartNew();
            var sb = new StringBuilder();
            int tokens = 0;
            await foreach (var piece in _executor.InferAsync(prompt, inference, ct).ConfigureAwait(false))
            {
                sb.Append(piece);
                tokens++;
            }
            return new TranslationResult(TranslationPrompt.CleanOutput(sb.ToString()), sw.Elapsed, tokens);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Recreate the executor so one failed generation cannot poison later ones.
            Log.Error("Translation failed", ex);
            _executor = new StatelessExecutor(_weights, _params) { ApplyTemplate = false };
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        _lock.Wait();
        try { _weights.Dispose(); }
        finally { _lock.Release(); }
    }
}
