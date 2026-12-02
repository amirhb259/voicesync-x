using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using NAudio.Wave;
using VoiceSyncX.Core.Models;
using Xunit.Abstractions;

namespace VoiceSyncX.Tests;

/// <summary>
/// Integration test that runs only when the real model files are installed locally (they are
/// multi-GB downloads, so CI runs unit tests only). Never fakes a result: missing models = skipped.
/// </summary>
public sealed class ModelFactAttribute : FactAttribute
{
    public ModelFactAttribute(params string[] modelIds)
    {
        var missing = modelIds.Select(ModelCatalog.Find).Where(m => m is null || !m.IsInstalled).Select(m => m?.FileName ?? "?").ToList();
        if (missing.Count > 0) Skip = $"Model(s) not installed: {string.Join(", ", missing)}";
        else if (Environment.GetEnvironmentVariable("VOICESYNCX_SKIP_MODEL_TESTS") == "1") Skip = "Model tests disabled by VOICESYNCX_SKIP_MODEL_TESTS.";
    }
}

public static class TestAudio
{
    public static string DataPath(string file) => Path.Combine(AppContext.BaseDirectory, "TestData", file);

    /// <summary>Reads any WAV file as 16 kHz mono float.</summary>
    public static float[] ReadWav16kMono(string path)
    {
        using var reader = new WaveFileReader(path);
        var provider = reader.ToSampleProvider();
        var all = new List<float>();
        var buf = new float[reader.WaveFormat.SampleRate * provider.WaveFormat.Channels];
        int read;
        while ((read = provider.Read(buf.AsSpan())) > 0)
        {
            for (int i = 0; i < read; i += provider.WaveFormat.Channels)
            {
                float sum = 0;
                for (int c = 0; c < provider.WaveFormat.Channels; c++) sum += buf[i + c];
                all.Add(sum / provider.WaveFormat.Channels);
            }
        }
        var mono = all.ToArray();
        if (reader.WaveFormat.SampleRate == 16000) return mono;
        var rs = new VoiceSyncX.Core.Audio.StreamingResampler(reader.WaveFormat.SampleRate, 16000);
        return rs.Process(mono).Concat(rs.Process(new float[64])).ToArray();
    }

    /// <summary>
    /// Synthesises real speech with an installed Windows voice (e.g. German "Hedda") as 16 kHz mono.
    /// Returns null if no voice for the culture is installed.
    /// </summary>
    public static float[]? Speak(string text, string culture)
    {
        using var synth = new SpeechSynthesizer();
        var voice = synth.GetInstalledVoices().FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.Name.Equals(culture, StringComparison.OrdinalIgnoreCase));
        if (voice is null) return null;
        synth.SelectVoice(voice.VoiceInfo.Name);
        using var ms = new MemoryStream();
        synth.SetOutputToAudioStream(ms, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
        synth.Speak(text);
        var bytes = ms.ToArray();
        var samples = new float[bytes.Length / 2];
        for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
        return samples;
    }

    public static void Report(ITestOutputHelper output, string message) => output.WriteLine(message);
}
