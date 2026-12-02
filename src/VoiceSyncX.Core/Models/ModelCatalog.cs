using VoiceSyncX.Core.Translation;

namespace VoiceSyncX.Core.Models;

public enum ModelKind
{
    Speech,
    Translation,
}

public sealed record ModelInfo(
    string Id,
    ModelKind Kind,
    string DisplayName,
    string Description,
    string FileName,
    string Url,
    long SizeBytes,
    string Sha256,
    string License,
    string LicenseUrl,
    /// <summary>Approximate VRAM needed when fully offloaded, in GiB.</summary>
    double VramGiB,
    PromptTemplate Template = PromptTemplate.ChatMlNoThink)
{
    public string SizeDisplay => SizeBytes >= 1L << 30
        ? (SizeBytes / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + " GB"
        : (SizeBytes / (double)(1L << 20)).ToString("0", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + " MB";
    public string LocalPath => Path.Combine(AppPaths.ModelsDirectory, FileName);
    public bool IsInstalled => File.Exists(LocalPath) && new FileInfo(LocalPath).Length == SizeBytes;
}

/// <summary>
/// Pinned model files. Sizes and SHA-256 hashes come from the Hugging Face LFS metadata and are
/// verified after every download; a mismatching file is never loaded.
/// </summary>
public static class ModelCatalog
{
    public static IReadOnlyList<ModelInfo> All { get; } = new ModelInfo[]
    {
        new("whisper-large-v3-turbo-q8", ModelKind.Speech,
            "Whisper large-v3-turbo (Q8)",
            "Höchste Genauigkeit und beste Spracherkennung. Für Grafikkarten empfohlen (ca. 0,3 s pro Satz; auf der CPU ca. 12 s).",
            "ggml-large-v3-turbo-q8_0.bin",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q8_0.bin",
            874_188_075, "317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1",
            "MIT", "https://github.com/openai/whisper/blob/main/LICENSE", 1.4),
        new("whisper-large-v3-turbo-q5", ModelKind.Speech,
            "Whisper large-v3-turbo (Q5)",
            "Fast gleiche Genauigkeit bei kleinerem Download und weniger Speicherbedarf.",
            "ggml-large-v3-turbo-q5_0.bin",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin",
            574_041_195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2",
            "MIT", "https://github.com/openai/whisper/blob/main/LICENSE", 1.0),
        new("whisper-small-q8", ModelKind.Speech,
            "Whisper small (Q8)",
            "Beste Wahl ohne Grafikkarte: ca. 1,5 s pro Satz auf einer modernen 8-Kern-CPU. Weniger robust bei Akzenten und Störgeräuschen.",
            "ggml-small-q8_0.bin",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q8_0.bin",
            264_464_607, "49c8fb02b65e6049d5fa6c04f81f53b867b5ec9540406812c643f177317f779f",
            "MIT", "https://github.com/openai/whisper/blob/main/LICENSE", 0.6),
        new("whisper-base-q8", ModelKind.Speech,
            "Whisper base (Q8)",
            "Für ältere Prozessoren. Am schnellsten, aber spürbar ungenauer.",
            "ggml-base-q8_0.bin",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base-q8_0.bin",
            81_768_585, "c577b9a86e7e048a0b7eada054f4dd79a56bbfa911fbdacf900ac5b567cbb7d9",
            "MIT", "https://github.com/openai/whisper/blob/main/LICENSE", 0.3),

        new("qwen3.5-9b-q4km", ModelKind.Translation,
            "Qwen3.5 9B (Q4_K_M)",
            "Beste Übersetzungsqualität. Benötigt ca. 7 GB Grafikspeicher.",
            "Qwen3.5-9B-Q4_K_M.gguf",
            "https://huggingface.co/unsloth/Qwen3.5-9B-GGUF/resolve/main/Qwen3.5-9B-Q4_K_M.gguf",
            5_680_522_464, "03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8",
            "Apache-2.0", "https://huggingface.co/Qwen/Qwen3.5-9B", 7.0),
        new("qwen3.5-4b-q4km", ModelKind.Translation,
            "Qwen3.5 4B (Q4_K_M)",
            "Gute Qualität, etwa doppelt so schnell. Empfohlen für CPU oder Grafikkarten unter 10 GB.",
            "Qwen3.5-4B-Q4_K_M.gguf",
            "https://huggingface.co/ggml-org/Qwen3.5-4B-GGUF/resolve/main/Qwen3.5-4B-Q4_K_M.gguf",
            3_032_091_584, "217002fa8008ef4fc6d548353a3aebef055a96e6ff8e0e2c0953ef8254a89c14",
            "Apache-2.0", "https://huggingface.co/Qwen/Qwen3.5-4B", 3.8),
    };

    public static ModelInfo? Find(string? id) => All.FirstOrDefault(m => m.Id == id);

    public static IEnumerable<ModelInfo> OfKind(ModelKind kind) => All.Where(m => m.Kind == kind);

    /// <summary>Recommended translation model for the available dedicated GPU memory.</summary>
    public static ModelInfo RecommendedTranslation(double dedicatedVramGiB, bool gpuUsable) =>
        gpuUsable && dedicatedVramGiB >= 12 ? Find("qwen3.5-9b-q4km")! : Find("qwen3.5-4b-q4km")!;

    public static ModelInfo RecommendedSpeech(bool gpuUsable) =>
        gpuUsable ? Find("whisper-large-v3-turbo-q8")! : Find("whisper-small-q8")!;
}
