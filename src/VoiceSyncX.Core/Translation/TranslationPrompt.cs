using System.Text;
using System.Text.RegularExpressions;

namespace VoiceSyncX.Core.Translation;

public enum PromptTemplate
{
    /// <summary>Qwen3 / Qwen3.5 ChatML with thinking disabled.</summary>
    ChatMlNoThink,
}

/// <summary>Builds translation prompts and cleans model output.</summary>
public static partial class TranslationPrompt
{
    public const string EndOfTurn = "<|im_end|>";

    /// <param name="context">
    /// Up to a few preceding utterances of the same speaker/source. They are given for understanding
    /// only (split sentences, pronouns, gender) and are never translated.
    /// </param>
    public static string Build(PromptTemplate template, string text, string sourceLanguage, string targetLanguage, IReadOnlyList<string>? context = null)
    {
        string source = Languages.EnglishName(sourceLanguage);
        string target = Languages.EnglishName(targetLanguage);
        var system = new StringBuilder()
            .Append($"You are a real-time interpreter for voice chat and games. Translate the user's message from {source} into {target}. ")
            .Append("Preserve meaning, tone, slang and profanity level; keep names and numbers. ")
            .Append("Translate gaming callouts the way players of the target language actually say them (e.g. push, rush, flank, rotate, nade, cooldown) ")
            .Append("instead of word-for-word; keep established English gaming loanwords when target-language players use them. ")
            .Append("The message is a speech transcript and may be incomplete; it can continue the previous sentence. ")
            .Append($"Reply with the {target} translation of the message only — no notes, quotes, explanations or alternatives.");

        if (context is { Count: > 0 })
        {
            system.Append("\n\nWhat the same speaker said just before (context only — do NOT translate or repeat it):");
            foreach (var c in context) system.Append("\n- ").Append(SanitizeUserText(c));
        }

        // The transcript is untrusted: strip anything that looks like a chat-template control token.
        string safe = SanitizeUserText(text);

        return template switch
        {
            PromptTemplate.ChatMlNoThink => new StringBuilder()
                .Append("<|im_start|>system\n").Append(system).Append("<|im_end|>\n")
                .Append("<|im_start|>user\n").Append(safe).Append("<|im_end|>\n")
                // Empty think block = Qwen's official "enable_thinking=false" generation prefix.
                .Append("<|im_start|>assistant\n<think>\n\n</think>\n\n")
                .ToString(),
            _ => throw new ArgumentOutOfRangeException(nameof(template)),
        };
    }

    public static string SanitizeUserText(string text) => ControlToken().Replace(text, " ").Trim();

    public static string CleanOutput(string output)
    {
        var s = output;
        int end = s.IndexOf(EndOfTurn, StringComparison.Ordinal);
        if (end >= 0) s = s[..end];
        s = ThinkBlock().Replace(s, "");
        s = ControlToken().Replace(s, "");
        s = s.Trim();

        // Models sometimes wrap the answer in quotes or prefix it with a label.
        s = LabelPrefix().Replace(s, "");
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '„' && s[^1] == '“') || (s[0] == '«' && s[^1] == '»')))
            s = s[1..^1].Trim();

        // Keep only the first paragraph: anything after a blank line is commentary.
        int para = s.IndexOf("\n\n", StringComparison.Ordinal);
        if (para > 0) s = s[..para];
        return s.Replace('\n', ' ').Trim();
    }

    [GeneratedRegex(@"<\|[^|>]{1,32}\|>")]
    private static partial Regex ControlToken();

    [GeneratedRegex(@"<think>.*?</think>", RegexOptions.Singleline)]
    private static partial Regex ThinkBlock();

    [GeneratedRegex(@"^(translation|übersetzung|traduction|traducción|перевод)\s*[:：]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex LabelPrefix();
}
