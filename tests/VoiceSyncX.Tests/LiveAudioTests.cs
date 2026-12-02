using System.Diagnostics;
using VoiceSyncX.Core.Pipeline;
using VoiceSyncX.Core.Settings;
using Xunit.Abstractions;

namespace VoiceSyncX.Tests;

/// <summary>
/// Full pipeline on live WASAPI capture: another process speaks through the default playback device
/// and the pipeline must produce a translated subtitle. Plays audible speech, so it only runs with
/// VOICESYNCX_AUDIO_TESTS=1 and installed models.
/// </summary>
public sealed class LiveAudioFactAttribute : FactAttribute
{
    public LiveAudioFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("VOICESYNCX_AUDIO_TESTS") != "1") Skip = "Set VOICESYNCX_AUDIO_TESTS=1 (plays audio on the speakers).";
        else if (!(Core.Models.ModelCatalog.Find("whisper-large-v3-turbo-q8")!.IsInstalled && Core.Models.ModelCatalog.Find("qwen3.5-4b-q4km")!.IsInstalled))
            Skip = "Models not installed.";
    }
}

[Collection("models")]
public sealed class LiveAudioTests(ITestOutputHelper output)
{
    private static Process Speak(string text, int repeats)
    {
        // A separate process (its own audio session), like Discord or a browser would be.
        var script = "Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                     "$v = $s.GetInstalledVoices() | ? { $_.VoiceInfo.Culture.Name -eq 'en-US' } | select -First 1; $s.SelectVoice($v.VoiceInfo.Name); " +
                     $"1..{repeats} | % {{ $s.Speak('{text}'); Start-Sleep -Milliseconds 700 }}";
        return Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false })!;
    }

    private async Task<Subtitle?> RunAsync(AppSettings settings, string text)
    {
        await using var pipeline = new TranslationPipeline();
        var tcs = new TaskCompletionSource<Subtitle>(TaskCreationOptions.RunContinuationsAsynchronously);
        pipeline.SubtitleReady += s => tcs.TrySetResult(s);
        pipeline.Notice += n => output.WriteLine($"notice: {n}");
        await pipeline.StartAsync(settings);
        output.WriteLine($"started: {pipeline.StatusText}");
        using var speaker = Speak(text, repeats: 3);
        var done = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(45)));
        try { speaker.Kill(true); } catch { }
        output.WriteLine($"sources: {string.Join(", ", pipeline.ActiveSources)}");
        await pipeline.StopAsync();
        return done == tcs.Task ? tcs.Task.Result : null;
    }

    private static AppSettings BaseSettings() => new()
    {
        TargetLanguage = "de",
        SpeechModelId = "whisper-large-v3-turbo-q8",
        TranslationModelId = "qwen3.5-4b-q4km",
        HideOnMicSpeech = false,
    };

    [LiveAudioFact]
    public async Task System_audio_loopback_produces_translation()
    {
        var s = BaseSettings();
        s.CaptureMode = CaptureMode.SystemAudio;
        var sub = await RunAsync(s, "The bridge is clear, we can cross now.");
        Assert.NotNull(sub);
        output.WriteLine($"{sub!.Original} -> {sub.Text} ({sub.Latency.TotalMilliseconds:0} ms)");
        Assert.Equal("en", sub.SourceLanguage);
        Assert.Contains("brücke", sub.Text.ToLowerInvariant());
    }

    [LiveAudioFact]
    public async Task Per_app_process_loopback_captures_only_the_selected_app()
    {
        var s = BaseSettings();
        s.CaptureMode = CaptureMode.SelectedApps;
        s.SelectedApps = new List<string> { "powershell" };
        var sub = await RunAsync(s, "The bridge is clear, we can cross now.");
        Assert.NotNull(sub);
        output.WriteLine($"{sub!.SourceName}: {sub.Original} -> {sub.Text} ({sub.Latency.TotalMilliseconds:0} ms)");
        Assert.StartsWith("powershell #", sub.SourceName);
        Assert.Contains("brücke", sub.Text.ToLowerInvariant());
    }
}
