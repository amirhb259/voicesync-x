namespace VoiceSyncX.Core.Pipeline;

/// <summary>
/// UI-independent state for the overlay: which lines are visible and when they expire.
/// Lines hide after the configured timeout or immediately when the user starts replying.
/// </summary>
public sealed class SubtitleBoard
{
    private readonly List<(Subtitle Subtitle, DateTimeOffset ShownAt)> _lines = new();
    private readonly Func<DateTimeOffset> _clock;

    public SubtitleBoard(Func<DateTimeOffset>? clock = null) => _clock = clock ?? (() => DateTimeOffset.Now);

    public int MaxLines { get; set; } = 2;
    public TimeSpan HideAfter { get; set; } = TimeSpan.FromSeconds(7);
    public bool HideOnUserSpeech { get; set; } = true;

    public IReadOnlyList<Subtitle> Visible => _lines.Select(l => l.Subtitle).ToList();
    public bool IsVisible => _lines.Count > 0;

    public event Action? Changed;

    public void Add(Subtitle subtitle)
    {
        _lines.Add((subtitle, _clock()));
        while (_lines.Count > Math.Max(1, MaxLines)) _lines.RemoveAt(0);
        Changed?.Invoke();
    }

    /// <summary>Called when the microphone detects the user speaking.</summary>
    public void OnUserSpeaking()
    {
        if (!HideOnUserSpeech || _lines.Count == 0) return;
        _lines.Clear();
        Changed?.Invoke();
    }

    /// <summary>Removes expired lines; call periodically (e.g. every 250 ms).</summary>
    public void Tick()
    {
        var now = _clock();
        int removed = _lines.RemoveAll(l => now - l.ShownAt >= HideAfter);
        if (removed > 0) Changed?.Invoke();
    }

    public void Clear()
    {
        if (_lines.Count == 0) return;
        _lines.Clear();
        Changed?.Invoke();
    }
}
