using System.Security.Cryptography;

namespace VoiceSyncX.Update;

/// <summary>
/// ECDSA P-256 / SHA-256 signatures (IEEE P1363 encoding) over the exact bytes of manifest.json.
/// The manifest pins the SHA-256 and size of the update package, so a valid signature
/// authenticates the package too.
/// </summary>
public static class ManifestSigner
{
    public const string Algorithm = "ECDSA-P256-SHA256";

    public static (string PrivateKeyPem, string PublicKeyPem) GenerateKeyPair()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
    }

    /// <summary>Stable short identifier of a public key (first 16 hex chars of SHA-256 over SPKI).</summary>
    public static string KeyId(string publicKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(publicKeyPem);
        var spki = key.ExportSubjectPublicKeyInfo();
        return Convert.ToHexStringLower(SHA256.HashData(spki))[..16];
    }

    public static SignatureFile Sign(ReadOnlySpan<byte> manifestBytes, string privateKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        if (key.KeySize != 256) throw new CryptographicException("Signing key must be ECDSA P-256.");
        var sig = key.SignData(manifestBytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var pub = key.ExportSubjectPublicKeyInfoPem();
        return new SignatureFile { KeyId = KeyId(pub), Algorithm = Algorithm, Signature = Convert.ToBase64String(sig) };
    }

    /// <summary>
    /// Verifies <paramref name="signature"/> against the trusted keys. Fails closed on any error.
    /// </summary>
    public static bool Verify(ReadOnlySpan<byte> manifestBytes, SignatureFile signature, IEnumerable<string> trustedPublicKeysPem)
    {
        if (signature.Algorithm != Algorithm) return false;
        byte[] sig;
        try { sig = Convert.FromBase64String(signature.Signature); }
        catch (FormatException) { return false; }
        if (sig.Length != 64) return false;

        foreach (var pem in trustedPublicKeysPem)
        {
            try
            {
                if (!string.Equals(KeyId(pem), signature.KeyId, StringComparison.Ordinal)) continue;
                using var key = ECDsa.Create();
                key.ImportFromPem(pem);
                if (key.VerifyData(manifestBytes, sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                    return true;
            }
            catch (CryptographicException)
            {
                // Malformed key or signature: treat as not verified.
            }
        }
        return false;
    }
}
