namespace VoiceSyncX.Core;

public sealed record Language(string Code, string EnglishName, string NativeName)
{
    public string Display => EnglishName == NativeName ? EnglishName : $"{NativeName} ({EnglishName})";
    public override string ToString() => Display;
}

/// <summary>Language metadata shared by speech recognition (Whisper codes) and translation.</summary>
public static class Languages
{
    /// <summary>Languages offered as translation targets (well covered by the bundled LLM catalog).</summary>
    public static IReadOnlyList<Language> TranslationTargets { get; } = new Language[]
    {
        new("en", "English", "English"),
        new("de", "German", "Deutsch"),
        new("fr", "French", "Français"),
        new("es", "Spanish", "Español"),
        new("it", "Italian", "Italiano"),
        new("pt", "Portuguese", "Português"),
        new("nl", "Dutch", "Nederlands"),
        new("pl", "Polish", "Polski"),
        new("cs", "Czech", "Čeština"),
        new("sv", "Swedish", "Svenska"),
        new("da", "Danish", "Dansk"),
        new("no", "Norwegian", "Norsk"),
        new("fi", "Finnish", "Suomi"),
        new("ro", "Romanian", "Română"),
        new("hu", "Hungarian", "Magyar"),
        new("el", "Greek", "Ελληνικά"),
        new("tr", "Turkish", "Türkçe"),
        new("ru", "Russian", "Русский"),
        new("uk", "Ukrainian", "Українська"),
        new("ar", "Arabic", "العربية"),
        new("fa", "Persian", "فارسی"),
        new("he", "Hebrew", "עברית"),
        new("hi", "Hindi", "हिन्दी"),
        new("id", "Indonesian", "Bahasa Indonesia"),
        new("vi", "Vietnamese", "Tiếng Việt"),
        new("th", "Thai", "ไทย"),
        new("zh", "Chinese", "中文"),
        new("ja", "Japanese", "日本語"),
        new("ko", "Korean", "한국어"),
    };

    private static readonly Dictionary<string, string> WhisperNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = "English", ["zh"] = "Chinese", ["de"] = "German", ["es"] = "Spanish", ["ru"] = "Russian",
        ["ko"] = "Korean", ["fr"] = "French", ["ja"] = "Japanese", ["pt"] = "Portuguese", ["tr"] = "Turkish",
        ["pl"] = "Polish", ["ca"] = "Catalan", ["nl"] = "Dutch", ["ar"] = "Arabic", ["sv"] = "Swedish",
        ["it"] = "Italian", ["id"] = "Indonesian", ["hi"] = "Hindi", ["fi"] = "Finnish", ["vi"] = "Vietnamese",
        ["he"] = "Hebrew", ["uk"] = "Ukrainian", ["el"] = "Greek", ["ms"] = "Malay", ["cs"] = "Czech",
        ["ro"] = "Romanian", ["da"] = "Danish", ["hu"] = "Hungarian", ["ta"] = "Tamil", ["no"] = "Norwegian",
        ["th"] = "Thai", ["ur"] = "Urdu", ["hr"] = "Croatian", ["bg"] = "Bulgarian", ["lt"] = "Lithuanian",
        ["la"] = "Latin", ["mi"] = "Maori", ["ml"] = "Malayalam", ["cy"] = "Welsh", ["sk"] = "Slovak",
        ["te"] = "Telugu", ["fa"] = "Persian", ["lv"] = "Latvian", ["bn"] = "Bengali", ["sr"] = "Serbian",
        ["az"] = "Azerbaijani", ["sl"] = "Slovenian", ["kn"] = "Kannada", ["et"] = "Estonian", ["mk"] = "Macedonian",
        ["br"] = "Breton", ["eu"] = "Basque", ["is"] = "Icelandic", ["hy"] = "Armenian", ["ne"] = "Nepali",
        ["mn"] = "Mongolian", ["bs"] = "Bosnian", ["kk"] = "Kazakh", ["sq"] = "Albanian", ["sw"] = "Swahili",
        ["gl"] = "Galician", ["mr"] = "Marathi", ["pa"] = "Punjabi", ["si"] = "Sinhala", ["km"] = "Khmer",
        ["sn"] = "Shona", ["yo"] = "Yoruba", ["so"] = "Somali", ["af"] = "Afrikaans", ["oc"] = "Occitan",
        ["ka"] = "Georgian", ["be"] = "Belarusian", ["tg"] = "Tajik", ["sd"] = "Sindhi", ["gu"] = "Gujarati",
        ["am"] = "Amharic", ["yi"] = "Yiddish", ["lo"] = "Lao", ["uz"] = "Uzbek", ["fo"] = "Faroese",
        ["ht"] = "Haitian Creole", ["ps"] = "Pashto", ["tk"] = "Turkmen", ["nn"] = "Nynorsk", ["mt"] = "Maltese",
        ["sa"] = "Sanskrit", ["lb"] = "Luxembourgish", ["my"] = "Myanmar", ["bo"] = "Tibetan", ["tl"] = "Tagalog",
        ["mg"] = "Malagasy", ["as"] = "Assamese", ["tt"] = "Tatar", ["haw"] = "Hawaiian", ["ln"] = "Lingala",
        ["ha"] = "Hausa", ["ba"] = "Bashkir", ["jw"] = "Javanese", ["su"] = "Sundanese", ["yue"] = "Cantonese",
    };

    /// <summary>All languages Whisper can recognise, sorted by English name.</summary>
    public static IReadOnlyList<Language> SpokenLanguages { get; } = WhisperNames
        .Select(kv => TranslationTargets.FirstOrDefault(t => t.Code == kv.Key) ?? new Language(kv.Key, kv.Value, kv.Value))
        .OrderBy(l => l.EnglishName, StringComparer.Ordinal)
        .ToArray();

    public static bool IsTranslationTarget(string? code) =>
        code is not null && TranslationTargets.Any(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    public static bool IsKnownSpoken(string? code) => code is not null && WhisperNames.ContainsKey(code);

    public static string EnglishName(string? code)
    {
        if (string.IsNullOrEmpty(code)) return "Unknown";
        var t = TranslationTargets.FirstOrDefault(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (t is not null) return t.EnglishName;
        return WhisperNames.TryGetValue(code, out var name) ? name : code;
    }

    /// <summary>Treat closely related variants as "the same language" (e.g. Norwegian Bokmål/Nynorsk).</summary>
    public static bool SameLanguage(string? a, string? b)
    {
        if (a is null || b is null) return false;
        static string Canon(string c) => c.ToLowerInvariant() switch
        {
            "nn" or "nb" => "no",
            "yue" => "zh",
            "jw" => "jv",
            var x => x,
        };
        return Canon(a) == Canon(b);
    }
}
