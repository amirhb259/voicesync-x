namespace VoiceSyncX.Core;

/// <param name="EnglishName">Used in prompts (models follow English instructions most reliably).</param>
/// <param name="Display">German name shown in the UI.</param>
public sealed record Language(string Code, string EnglishName, string Display)
{
    public override string ToString() => Display;
}

/// <summary>Language metadata shared by speech recognition (Whisper codes) and translation.</summary>
public static class Languages
{
    /// <summary>Languages offered as translation targets (well covered by the bundled LLM catalog).</summary>
    public static IReadOnlyList<Language> TranslationTargets { get; } = new Language[]
    {
        new("en", "English", "Englisch"),
        new("de", "German", "Deutsch"),
        new("fr", "French", "Französisch"),
        new("es", "Spanish", "Spanisch"),
        new("it", "Italian", "Italienisch"),
        new("pt", "Portuguese", "Portugiesisch"),
        new("nl", "Dutch", "Niederländisch"),
        new("pl", "Polish", "Polnisch"),
        new("cs", "Czech", "Tschechisch"),
        new("sv", "Swedish", "Schwedisch"),
        new("da", "Danish", "Dänisch"),
        new("no", "Norwegian", "Norwegisch"),
        new("fi", "Finnish", "Finnisch"),
        new("ro", "Romanian", "Rumänisch"),
        new("hu", "Hungarian", "Ungarisch"),
        new("el", "Greek", "Griechisch"),
        new("tr", "Turkish", "Türkisch"),
        new("ru", "Russian", "Russisch"),
        new("uk", "Ukrainian", "Ukrainisch"),
        new("ar", "Arabic", "Arabisch"),
        new("fa", "Persian", "Persisch"),
        new("he", "Hebrew", "Hebräisch"),
        new("hi", "Hindi", "Hindi"),
        new("id", "Indonesian", "Indonesisch"),
        new("vi", "Vietnamese", "Vietnamesisch"),
        new("th", "Thai", "Thailändisch"),
        new("zh", "Chinese", "Chinesisch"),
        new("ja", "Japanese", "Japanisch"),
        new("ko", "Korean", "Koreanisch"),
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
        .Select(kv => TranslationTargets.FirstOrDefault(t => t.Code == kv.Key) ?? new Language(kv.Key, kv.Value, GermanName(kv.Key, kv.Value)))
        .OrderBy(l => l.Display, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("de-DE"), true))
        .ToArray();

    /// <summary>German language name from the OS ICU data, falling back to the English name.</summary>
    private static string GermanName(string code, string fallback)
    {
        var name = GermanFromIcu(code);
        return string.IsNullOrWhiteSpace(name) || name.Equals(code, StringComparison.OrdinalIgnoreCase) ? fallback : name;
    }

    private static string? GermanFromIcu(string code)
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            return new System.Globalization.CultureInfo(code).DisplayName;
        }
        catch { return null; }
        finally { System.Globalization.CultureInfo.CurrentUICulture = previous; }
    }

    public static bool IsTranslationTarget(string? code) =>
        code is not null && TranslationTargets.Any(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    public static bool IsKnownSpoken(string? code) => code is not null && WhisperNames.ContainsKey(code);

    public static string EnglishName(string? code)
    {
        if (string.IsNullOrEmpty(code) || code == "auto") return "the original language";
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
