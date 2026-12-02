namespace VoiceSyncX.Update;

/// <summary>
/// Public keys trusted to sign update manifests. The private key never enters this repository;
/// it lives in the GitHub Actions secret UPDATE_SIGNING_KEY. Add a new key here (and keep the old
/// one for at least one release) to rotate keys.
/// </summary>
public static class UpdateKeys
{
    public static readonly string[] Trusted =
    {
        """
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE7CeAObqfW8B1yQtEuayTuYug+Je+
GlsuOhlUUkdqdnArotaegfAf8VWrlDxyrgE0AuanX5iZMOVNvpHZ3f5kxw==
-----END PUBLIC KEY-----
""",
        // KEY-PLACEHOLDER (replaced by tools/VoiceSyncX.ReleaseTool keygen)
    };
}
