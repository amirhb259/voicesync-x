using NAudio.Wave;

namespace VoiceSyncX.Core.Audio;

/// <summary>Converts raw WASAPI buffers in any common PCM / float layout to mono float samples.</summary>
public static class SampleConverter
{
    private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    public static bool IsFloat(WaveFormat f) =>
        f.Encoding == WaveFormatEncoding.IeeeFloat ||
        (f is WaveFormatExtensible ext && ext.SubFormat == IeeeFloatSubFormat);

    /// <summary>Downmixes interleaved frames to mono. Returns the number of mono samples written.</summary>
    public static int ToMono(ReadOnlySpan<byte> buffer, WaveFormat format, Span<float> destination)
    {
        int channels = Math.Max(1, format.Channels);
        int bytesPerSample = format.BitsPerSample / 8;
        int frameBytes = bytesPerSample * channels;
        if (frameBytes == 0) return 0;
        int frames = Math.Min(buffer.Length / frameBytes, destination.Length);
        bool isFloat = IsFloat(format);
        float inv = 1f / channels;

        for (int i = 0; i < frames; i++)
        {
            var frame = buffer.Slice(i * frameBytes, frameBytes);
            float sum = 0;
            for (int c = 0; c < channels; c++)
            {
                var s = frame.Slice(c * bytesPerSample, bytesPerSample);
                sum += ReadSample(s, bytesPerSample, isFloat);
            }
            destination[i] = sum * inv;
        }
        return frames;
    }

    private static float ReadSample(ReadOnlySpan<byte> s, int bytes, bool isFloat)
    {
        switch (bytes)
        {
            case 4 when isFloat:
                return BitConverter.ToSingle(s);
            case 4:
                return BitConverter.ToInt32(s) / 2147483648f;
            case 3:
                int v = s[0] | (s[1] << 8) | (s[2] << 16);
                if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                return v / 8388608f;
            case 2:
                return BitConverter.ToInt16(s) / 32768f;
            case 1:
                return (s[0] - 128) / 128f;
            case 8 when isFloat:
                return (float)BitConverter.ToDouble(s);
            default:
                return 0;
        }
    }
}
