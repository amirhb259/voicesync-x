using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace VoiceSyncX.Core.Vad;

public interface IVoiceActivityDetector : IDisposable
{
    /// <summary>Samples per frame expected by <see cref="Process"/>.</summary>
    int FrameSize { get; }

    /// <summary>Returns the speech probability (0..1) for one frame of 16 kHz mono audio.</summary>
    float Process(ReadOnlySpan<float> frame);

    void Reset();
}

/// <summary>
/// Silero VAD (MIT, snakers4/silero-vad) running on ONNX Runtime CPU. ~0.1 ms per 32 ms frame, robust
/// against music and game sound effects, unlike energy-based detection.
/// </summary>
public sealed class SileroVad : IVoiceActivityDetector
{
    public const int SampleRate = 16000;
    private const int ContextSize = 64;
    private const int StateSize = 2 * 1 * 128;

    private readonly InferenceSession _session;
    private readonly float[] _input = new float[ContextSize + 512];
    private float[] _state = new float[StateSize];
    private readonly long[] _sr = { SampleRate };
    private readonly string _stateOutName;
    private readonly string _probOutName;

    public SileroVad(string modelPath)
    {
        var options = new SessionOptions
        {
            InterOpNumThreads = 1,
            IntraOpNumThreads = 1,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
        };
        _session = new InferenceSession(modelPath, options);
        var outs = _session.OutputMetadata.Keys.ToList();
        _probOutName = outs.First(n => n.Equals("output", StringComparison.OrdinalIgnoreCase));
        _stateOutName = outs.First(n => n.StartsWith("state", StringComparison.OrdinalIgnoreCase));
    }

    public int FrameSize => 512;

    public float Process(ReadOnlySpan<float> frame)
    {
        if (frame.Length != FrameSize) throw new ArgumentException($"Frame must be {FrameSize} samples.", nameof(frame));
        frame.CopyTo(_input.AsSpan(ContextSize));

        var inputTensor = new DenseTensor<float>(_input, new[] { 1, _input.Length });
        var stateTensor = new DenseTensor<float>(_state, new[] { 2, 1, 128 });
        var srTensor = new DenseTensor<long>(_sr, Array.Empty<int>());

        using var results = _session.Run(new[]
        {
            NamedOnnxValue.CreateFromTensor("input", inputTensor),
            NamedOnnxValue.CreateFromTensor("state", stateTensor),
            NamedOnnxValue.CreateFromTensor("sr", srTensor),
        });

        float prob = 0;
        foreach (var r in results)
        {
            if (r.Name == _probOutName) prob = r.AsTensor<float>().GetValue(0);
            else if (r.Name == _stateOutName) _state = r.AsTensor<float>().ToArray();
        }

        // Carry the last 64 samples as left context for the next frame (Silero v5+ protocol).
        Array.Copy(_input, _input.Length - ContextSize, _input, 0, ContextSize);
        return prob;
    }

    public void Reset()
    {
        Array.Clear(_state);
        Array.Clear(_input);
    }

    public void Dispose() => _session.Dispose();
}
