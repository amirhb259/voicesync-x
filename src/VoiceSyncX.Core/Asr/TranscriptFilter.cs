using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VoiceSyncX.Core.Asr;

/// <summary>
/// Removes Whisper's well-known hallucinations (subtitle credits, "thanks for watching", sound
/// annotations, repetition loops) that appear on music, noise or silence.
/// </summary>
public static partial class TranscriptFilter
{
    // Normalised (lower-case, no punctuation) phrases Whisper emits on non-speech audio.
    private static readonly HashSet<string> Hallucinations = new HashSet<string>(new[]
    {
        "thanks for watching", "thank you for watching", "thank you so much for watching",
        "please subscribe", "subscribe to my channel", "like and subscribe",
        "subtitles by the amaraorg community", "transcription by castingwords",
        "untertitel im auftrag des zdf fur funk 2017", "untertitel im auftrag des zdf 2017", "untertitel im auftrag des zdf",
        "untertitel der amaraorg community", "untertitelung des zdf fur funk 2017", "vielen dank fur ihre aufmerksamkeit",
        "vielen dank furs zuschauen", "danke furs zuschauen", "bis zum nachsten mal",
        "sous titres realises para la communaute damaraorg", "soustitrage st 501", "merci davoir regarde",
        "subtitulos realizados por la comunidad de amaraorg", "gracias por ver el video",
        "продолжение следует", "субтитры сделал dimatorzok", "субтитры создавал dimatorzok", "редактор субтитров асинкевич",
        "спасибо за просмотр", "ご視聴ありがとうございました", "チャンネル登録をお願いします", "字幕由amaraorg社区提供",
        "请不吝点赞 订阅 转发 打赏支持明镜与点点栏目", "시청해주셔서 감사합니다", "napisy wykonane przez spolecznosc amaraorg",
        "altyazi mk", "izlediginiz icin tesekkurler",
    }.Select(Normalize), StringComparer.Ordinal);

    // Short phrases that are real replies but also typical hallucinations: dropped only when
    // Whisper itself is not confident that there was speech.
    private static readonly HashSet<string> SuspiciousShort = new HashSet<string>(new[]
    {
        "thank you", "thanks", "bye", "you", "so", "uh", "um", "hmm", "okay", "danke", "tschuss",
    }.Select(Normalize), StringComparer.Ordinal);

    [GeneratedRegex(@"[\[\(\*♪♫][^\]\)\*♪♫]{0,40}[\]\)\*♪♫]")]
    private static partial Regex SoundAnnotation();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultiSpace();

    public static string? Clean(Recognition r, float minAverageProbability = 0.35f)
    {
        var text = SoundAnnotation().Replace(r.Text, " ");
        text = text.Replace("♪", " ").Replace("♫", " ");
        text = MultiSpace().Replace(text, " ").Trim().Trim('-', '–', '—', '"', '\'', ' ');
        if (text.Length == 0) return null;

        var norm = Normalize(text);
        if (norm.Length == 0 || Hallucinations.Contains(norm)) return null;
        if (SuspiciousShort.Contains(norm) && (r.NoSpeechProbability > 0.25f || r.AverageProbability < 0.7f)) return null;
        if (norm.Contains("amaraorg", StringComparison.Ordinal) || norm.Contains("untertitel im auftrag", StringComparison.Ordinal))
            return null;

        // Low-confidence output on likely non-speech is almost always invented text.
        if (r.NoSpeechProbability > 0.6f && r.AverageProbability < 0.5f) return null;
        if (r.AverageProbability < minAverageProbability) return null;

        return CollapseRepetitions(text);
    }

    /// <summary>Collapses "word word word word ..." loops to at most two repetitions.</summary>
    public static string CollapseRepetitions(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 6) return text;

        for (int n = 1; n <= 4; n++)
        {
            var output = new List<string>(words.Length);
            int i = 0;
            while (i < words.Length)
            {
                output.Add(words[i]);
                i++;
                if (output.Count >= n * 3)
                {
                    // Count consecutive repeats of the last n-gram.
                    int repeats = 1;
                    while (output.Count >= n * (repeats + 1) && NgramEqual(output, output.Count - n, output.Count - n * (repeats + 1), n))
                        repeats++;
                    if (repeats > 2) output.RemoveRange(output.Count - n * (repeats - 2), n * (repeats - 2));
                }
            }
            words = output.ToArray();
        }
        return string.Join(' ', words);
    }

    private static bool NgramEqual(List<string> w, int a, int b, int n)
    {
        for (int k = 0; k < n; k++)
            if (!string.Equals(Normalize(w[a + k]), Normalize(w[b + k]), StringComparison.Ordinal)) return false;
        return true;
    }

    public static string Normalize(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (char.IsWhiteSpace(c) && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().Trim().Normalize(NormalizationForm.FormC);
    }
}
