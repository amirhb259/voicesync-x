namespace VoiceSyncX.Core.Audio;

/// <summary>
/// Streaming mono resampler using a Kaiser-windowed sinc kernel with an anti-aliasing cutoff.
/// Quality is far above what Whisper needs (it operates on 16 kHz log-mel features) while staying
/// cheap enough to run on the WASAPI capture thread.
/// </summary>
public sealed class StreamingResampler
{
    private const int HalfTaps = 16; // 32-tap kernel
    private readonly double _ratio; // input rate / output rate
    private readonly double _cutoff; // normalised to input Nyquist
    private readonly List<float> _history = new();
    private double _position; // fractional read position within _history (in input samples)

    public StreamingResampler(int inputRate, int outputRate)
    {
        if (inputRate <= 0 || outputRate <= 0) throw new ArgumentOutOfRangeException(nameof(inputRate));
        InputRate = inputRate;
        OutputRate = outputRate;
        _ratio = (double)inputRate / outputRate;
        _cutoff = Math.Min(1.0, 1.0 / _ratio) * 0.95;
        // Prime with silence so the first output sample has a full left-hand context.
        for (int i = 0; i < HalfTaps; i++) _history.Add(0f);
        _position = HalfTaps;
    }

    public int InputRate { get; }
    public int OutputRate { get; }

    /// <summary>Feeds input samples and returns all output samples that can be produced so far.</summary>
    public float[] Process(ReadOnlySpan<float> input)
    {
        if (InputRate == OutputRate) return input.ToArray();

        foreach (var s in input) _history.Add(s);

        var output = new List<float>((int)(input.Length / _ratio) + 2);
        while (_position + HalfTaps < _history.Count)
        {
            output.Add(Interpolate(_position));
            _position += _ratio;
        }

        // Drop consumed history, keeping enough left context for the kernel.
        int drop = (int)Math.Floor(_position) - HalfTaps;
        if (drop > 0)
        {
            _history.RemoveRange(0, drop);
            _position -= drop;
        }
        return output.ToArray();
    }

    private float Interpolate(double pos)
    {
        int center = (int)Math.Floor(pos);
        double frac = pos - center;
        double sum = 0, weightSum = 0;
        for (int k = -HalfTaps + 1; k <= HalfTaps; k++)
        {
            int idx = center + k;
            if (idx < 0 || idx >= _history.Count) continue;
            double x = k - frac;
            double w = Sinc(x * _cutoff) * _cutoff * Kaiser(x / HalfTaps);
            sum += _history[idx] * w;
            weightSum += w;
        }
        // Normalise DC gain so the filter has unity passband gain regardless of fractional phase.
        return weightSum == 0 ? 0f : (float)(sum / weightSum);
    }

    private static double Sinc(double x) => Math.Abs(x) < 1e-9 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);

    private static double Kaiser(double t)
    {
        const double beta = 8.0;
        if (Math.Abs(t) > 1) return 0;
        return BesselI0(beta * Math.Sqrt(1 - t * t)) / BesselI0(beta);
    }

    private static double BesselI0(double x)
    {
        double sum = 1, term = 1, half = x / 2;
        for (int k = 1; k < 25; k++)
        {
            term *= half / k;
            sum += term * term;
        }
        return sum;
    }
}
