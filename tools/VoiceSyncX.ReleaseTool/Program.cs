using System.Security.Cryptography;
using System.Text.RegularExpressions;
using VoiceSyncX.Update;

// vsx-release — release signing helper used locally and by .github/workflows/release.yml.
//   keygen   --private-out <file> --keys-source <UpdateKeys.cs>
//   manifest --version <v> --package <zip> --package-url <url> [--setup <exe> --setup-url <url>] [--notes-file <md>] [--notes-url <url>] --out <manifest.json>
//   sign     --manifest <manifest.json> (--key-file <pem> | --key-env <VAR>) --out <manifest.json.sig>
//   verify   --manifest <manifest.json> --sig <manifest.json.sig>
//   sha256   <file>

var cmd = args.Length > 0 ? args[0] : "help";
var opts = ParseOptions(args.Skip(1).ToArray());
try
{
    switch (cmd)
    {
        case "keygen":
        {
            var privOut = Required(opts, "private-out");
            if (File.Exists(privOut)) throw new InvalidOperationException($"Refusing to overwrite existing key {privOut}.");
            var (priv, pub) = ManifestSigner.GenerateKeyPair();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(privOut))!);
            File.WriteAllText(privOut, priv);
            Console.WriteLine($"Private key written to {privOut} — keep it secret, back it up, never commit it.");
            Console.WriteLine($"Key id: {ManifestSigner.KeyId(pub)}");
            if (opts.TryGetValue("keys-source", out var src))
            {
                var text = File.ReadAllText(src);
                var literal = "\"\"\"\n" + pub.Trim() + "\n\"\"\",";
                var updated = text.Replace("// KEY-PLACEHOLDER (replaced by tools/VoiceSyncX.ReleaseTool keygen)", literal + "\n        // KEY-PLACEHOLDER (replaced by tools/VoiceSyncX.ReleaseTool keygen)");
                if (updated == text) throw new InvalidOperationException("Placeholder not found in keys source.");
                File.WriteAllText(src, updated);
                Console.WriteLine($"Public key added to {src}");
            }
            else
            {
                Console.WriteLine(pub);
            }
            break;
        }
        case "manifest":
        {
            var version = Required(opts, "version");
            ManifestVersion.Parse(version);
            var package = Required(opts, "package");
            var manifest = new UpdateManifest
            {
                Version = version,
                Released = DateTimeOffset.UtcNow,
                Notes = opts.TryGetValue("notes-file", out var nf) ? ExtractNotes(File.ReadAllText(nf), version) : "",
                NotesUrl = opts.GetValueOrDefault("notes-url"),
                Package = Describe(package, Required(opts, "package-url")),
                Setup = opts.TryGetValue("setup", out var setup) ? Describe(setup, Required(opts, "setup-url")) : null,
            };
            File.WriteAllBytes(Required(opts, "out"), manifest.ToJsonBytes());
            Console.WriteLine($"Manifest for {version}: package {manifest.Package.Size:N0} bytes, sha256 {manifest.Package.Sha256}");
            break;
        }
        case "sign":
        {
            var manifestBytes = File.ReadAllBytes(Required(opts, "manifest"));
            string pem = opts.TryGetValue("key-file", out var kf)
                ? File.ReadAllText(kf)
                : Environment.GetEnvironmentVariable(Required(opts, "key-env")) ?? throw new InvalidOperationException("Signing key environment variable is empty.");
            var sig = ManifestSigner.Sign(manifestBytes, pem);
            // Self-check against the keys compiled into the app: never publish an update the app would reject.
            if (!ManifestSigner.Verify(manifestBytes, sig, UpdateKeys.Trusted))
                throw new InvalidOperationException($"Signing key {sig.KeyId} is not in UpdateKeys.Trusted — installed apps would reject this update.");
            File.WriteAllBytes(Required(opts, "out"), sig.ToJsonBytes());
            Console.WriteLine($"Signed with key {sig.KeyId}.");
            break;
        }
        case "verify":
        {
            var manifestBytes = File.ReadAllBytes(Required(opts, "manifest"));
            var sig = SignatureFile.Parse(File.ReadAllBytes(Required(opts, "sig")));
            bool ok = ManifestSigner.Verify(manifestBytes, sig, UpdateKeys.Trusted);
            Console.WriteLine(ok ? "Signature OK." : "Signature INVALID.");
            return ok ? 0 : 2;
        }
        case "sha256":
            Console.WriteLine(Sha256(args[1]));
            break;
        default:
            Console.WriteLine("vsx-release keygen | manifest | sign | verify | sha256 (see Program.cs header)");
            return cmd == "help" ? 0 : 1;
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

static PackageInfo Describe(string file, string url) => new() { Url = url, Size = new FileInfo(file).Length, Sha256 = Sha256(file) };

static string Sha256(string file)
{
    using var fs = File.OpenRead(file);
    return Convert.ToHexStringLower(SHA256.HashData(fs));
}

static string ExtractNotes(string changelog, string version)
{
    // Takes the "## [version]" section of a Keep-a-Changelog file.
    var m = Regex.Match(changelog, $@"^##\s*\[?v?{Regex.Escape(version)}\]?[^\n]*\n(?<body>.*?)(?=^##\s|\z)", RegexOptions.Multiline | RegexOptions.Singleline);
    return m.Success ? m.Groups["body"].Value.Trim() : "";
}

static Dictionary<string, string> ParseOptions(string[] a)
{
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (int i = 0; i < a.Length; i++)
    {
        if (!a[i].StartsWith("--")) continue;
        d[a[i][2..]] = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[++i] : "true";
    }
    return d;
}

static string Required(Dictionary<string, string> o, string key) =>
    o.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : throw new ArgumentException($"--{key} is required.");
