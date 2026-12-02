namespace VoiceSyncX.Core.Vad;

public sealed record SpeechSegment(
    string SourceName,
    float[] Samples,
    long CapturedEndTimestamp,
    bool WasForcedCut)
{
    public TimeSpan Duration => TimeSpan.FromSeconds(Samples.Length / 16000.0);
}

public sealed class SegmenterOptions
{
    public float Threshold { get; init; } = 0.5f;
    public int EndOfSpeechSilenceMs { get; init; } = 450;
    public int MaxSegmentMs { get; init; } = 9000;
    public int MinSpeechMs { get; init; } = 250;
    public int PreRollMs { get; init; } = 250;
    public int TrailingPadMs { get; init; } = 150;
}

/// <summary>
/// Turns a continuous 16 kHz stream into utterances using a VAD with hysteresis.
/// An utterance ends after <see cref="SegmenterOptions.EndOfSpeechSilenceMs"/> of non-speech, or is
/// cut at <see cref="SegmenterOptions.MaxSegmentMs"/> (at the quietest recent frame) to bound latency.
/// </summary>
public sealed class SpeechSegmenter
{
    private const int SampleRate = 16000;
    private readonly IVoiceActivityDetector _vad;
    private readonly SegmenterOptions _o;
    private readonly string _sourceName;
    private readonly int _frame;
    private readonly float[] _pending;
    private int _pendingCount;

    private readonly Queue<float[]> _preRoll = new();
    private readonly List<float> _speech = new();
    private readonly List<float> _frameProbs = new();
    private bool _inSpeech;
    private int _silenceFrames;
    private int _speechFrames;

    public SpeechSegmenter(IVoiceActivityDetector vad, SegmenterOptions options, string sourceName)
    {
        _vad = vad;
        _o = options;
        _sourceName = sourceName;
        _frame = vad.FrameSize;
        _pending = new float[_frame];
    }

    public bool InSpeech => _inSpeech;

    /// <summary>Latest speech probability, for level meters.</summary>
    public float LastProbability { get; private set; }

    private int FrameMs => _frame * 1000 / SampleRate;
    private float LowThreshold => Math.Max(0.05f, _o.Threshold - 0.15f);

    /// <summary>Feeds samples; invokes <paramref name="onSegment"/> for each completed utterance.</summary>
    public void Push(ReadOnlySpan<float> samples, Action<SpeechSegment> onSegment)
    {
        int i = 0;
        while (i < samples.Length)
        {
            int take = Math.Min(_frame - _pendingCount, samples.Length - i);
            samples.Slice(i, take).CopyTo(_pending.AsSpan(_pendingCount));
            _pendingCount += take;
            i += take;
            if (_pendingCount == _frame)
            {
                ProcessFrame(_pending, onSegment);
                _pendingCount = 0;
            }
        }
    }

    /// <summary>Emits any in-progress utterance (e.g. when capture stops).</summary>
    public void Flush(Action<SpeechSegment> onSegment)
    {
        if (_inSpeech) Emit(onSegment, forced: false, trimTrailingFrames: _silenceFrames);
        Reset();
    }

    public void Reset()
    {
        _vad.Reset();
        _preRoll.Clear();
        _speech.Clear();
        _frameProbs.Clear();
        _inSpeech = false;
        _silenceFrames = 0;
        _speechFrames = 0;
        _pendingCount = 0;
    }

    private void ProcessFrame(float[] frame, Action<SpeechSegment> onSegment)
    {
        float p = _vad.Process(frame);
        LastProbability = p;

        if (!_inSpeech)
        {
            _preRoll.Enqueue((float[])frame.Clone());
            int maxPre = Math.Max(1, _o.PreRollMs / FrameMs);
            while (_preRoll.Count > maxPre) _preRoll.Dequeue();

            if (p >= _o.Threshold)
            {
                _inSpeech = true;
                _silenceFrames = 0;
                _speechFrames = 1;
                foreach (var f in _preRoll)
                {
                    _speech.AddRange(f);
                    _frameProbs.Add(0);
                }
                _frameProbs[^1] = p;
                _preRoll.Clear();
            }
            return;
        }

        _speech.AddRange(frame);
        _frameProbs.Add(p);
        if (p >= LowThreshold)
        {
            if (p >= _o.Threshold) _speechFrames++;
            _silenceFrames = 0;
        }
        else
        {
            _silenceFrames++;
        }

        if (_silenceFrames * FrameMs >= _o.EndOfSpeechSilenceMs)
        {
            Emit(onSegment, forced: false, trimTrailingFrames: _silenceFrames);
            ResetUtterance();
            return;
        }

        if (_speech.Count >= _o.MaxSegmentMs * SampleRate / 1000)
        {
            ForceCut(onSegment);
        }
    }

    private void ForceCut(Action<SpeechSegment> onSegment)
    {
        // Cut at the least speech-like frame within the last 1.5 s to avoid splitting words.
        int frames = _frameProbs.Count;
        int window = Math.Min(frames - 1, 1500 / FrameMs);
        int cutFrame = frames;
        float best = float.MaxValue;
        for (int f = frames - window; f < frames; f++)
        {
            if (_frameProbs[f] < best)
            {
                best = _frameProbs[f];
                cutFrame = f + 1;
            }
        }

        int cutSample = Math.Min(_speech.Count, cutFrame * _frame);
        var carry = _speech.GetRange(cutSample, _speech.Count - cutSample).ToArray();
        var carryProbs = _frameProbs.GetRange(Math.Min(cutFrame, frames), frames - Math.Min(cutFrame, frames));

        _speech.RemoveRange(cutSample, _speech.Count - cutSample);
        _frameProbs.RemoveRange(Math.Min(cutFrame, frames), carryProbs.Count);
        _speechFrames = _frameProbs.Count(x => x >= _o.Threshold); // only frames of the emitted part count
        Emit(onSegment, forced: true, trimTrailingFrames: 0);

        // Continue the utterance with the remainder.
        _speech.Clear();
        _frameProbs.Clear();
        _speech.AddRange(carry);
        _frameProbs.AddRange(carryProbs);
        _speechFrames = carryProbs.Count(x => x >= _o.Threshold);
        _silenceFrames = 0;
        _inSpeech = true;
    }

    private void Emit(Action<SpeechSegment> onSegment, bool forced, int trimTrailingFrames)
    {
        if (_speechFrames * FrameMs >= _o.MinSpeechMs)
        {
            int keepTrailing = Math.Min(trimTrailingFrames, Math.Max(0, _o.TrailingPadMs / FrameMs));
            int trimSamples = Math.Max(0, (trimTrailingFrames - keepTrailing) * _frame);
            int length = Math.Max(0, _speech.Count - trimSamples);
            if (length > 0)
            {
                var samples = new float[length];
                _speech.CopyTo(0, samples, 0, length);
                onSegment(new SpeechSegment(_sourceName, samples, System.Diagnostics.Stopwatch.GetTimestamp(), forced));
            }
        }
    }

    private void ResetUtterance()
    {
        _speech.Clear();
        _frameProbs.Clear();
        _inSpeech = false;
        _silenceFrames = 0;
        _speechFrames = 0;
    }
}
