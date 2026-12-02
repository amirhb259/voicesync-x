using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoiceSyncX.Update;

public sealed class PackageInfo
{
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
}

/// <summary>Signed description of a release. Published as manifest.json + manifest.json.sig.</summary>
public sealed class UpdateManifest
{
    public int Schema { get; set; } = 1;
    public string Product { get; set; } = "VoiceSyncX";
    public string Version { get; set; } = "";
    public string Channel { get; set; } = "stable";
    public DateTimeOffset Released { get; set; }
    public string Notes { get; set; } = "";
    public string? NotesUrl { get; set; }
    /// <summary>Minimum Windows build that can run this release.</summary>
    public int MinimumWindowsBuild { get; set; } = 19041;
    public PackageInfo Package { get; set; } = new();
    public PackageInfo? Setup { get; set; }

    public Version ParsedVersion => ManifestVersion.Parse(Version);

    public static UpdateManifest Parse(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize(json, UpdateJsonContext.Default.UpdateManifest)
        ?? throw new FormatException("Empty update manifest.");

    public byte[] ToJsonBytes() => JsonSerializer.SerializeToUtf8Bytes(this, UpdateJsonContext.Default.UpdateManifest);
}

/// <summary>Detached signature file (manifest.json.sig).</summary>
public sealed class SignatureFile
{
    public string KeyId { get; set; } = "";
    public string Algorithm { get; set; } = ManifestSigner.Algorithm;
    public string Signature { get; set; } = "";

    public static SignatureFile Parse(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize(json, UpdateJsonContext.Default.SignatureFile)
        ?? throw new FormatException("Empty signature file.");

    public byte[] ToJsonBytes() => JsonSerializer.SerializeToUtf8Bytes(this, UpdateJsonContext.Default.SignatureFile);
}

public static partial class ManifestVersion
{
    /// <summary>
    /// Strict "major.minor.patch" check for anything that becomes part of a path (install folders,
    /// download names). Rejects suffixes, separators and "..".
    /// </summary>
    public static bool IsStrict(string? text) => text is not null && StrictPattern().IsMatch(text);

    public static string RequireStrict(string? text) =>
        IsStrict(text) ? text! : throw new FormatException($"Ungültige Versionsnummer: '{text}'.");

    [System.Text.RegularExpressions.GeneratedRegex(@"^\d{1,4}\.\d{1,4}\.\d{1,6}$")]
    private static partial System.Text.RegularExpressions.Regex StrictPattern();

    /// <summary>Parses "1.2.3" or "v1.2.3" (pre-release suffixes are ignored for ordering).</summary>
    public static Version Parse(string text)
    {
        var t = text.Trim().TrimStart('v', 'V');
        int dash = t.IndexOfAny(['-', '+']);
        if (dash >= 0) t = t[..dash];
        var v = System.Version.Parse(t);
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public static bool TryParse(string? text, out Version version)
    {
        try
        {
            version = Parse(text ?? "");
            return true;
        }
        catch
        {
            version = new Version(0, 0, 0);
            return false;
        }
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(UpdateManifest))]
[JsonSerializable(typeof(SignatureFile))]
[JsonSerializable(typeof(InstallState))]
internal sealed partial class UpdateJsonContext : JsonSerializerContext;
