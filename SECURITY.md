# Security policy

## Reporting a vulnerability

Please report vulnerabilities privately through
[GitHub Security Advisories](https://github.com/amirhb259/voicesync-x/security/advisories/new)
rather than a public issue. You will get a response within 7 days.

## Design

- Runs entirely as the current user; never requests administrator rights.
- No network services are opened. Outbound connections only to Hugging Face (model downloads the
  user starts) and GitHub Releases (update checks, can be disabled).
- Model files are pinned by SHA-256 and size; mismatching files are deleted, never loaded.
- Updates: ECDSA P-256 signed manifest → SHA-256/size-checked package → zip-slip-safe extraction
  → side-by-side install → health-checked start with automatic rollback. Details in
  [docs/UPDATES.md](docs/UPDATES.md).
- The overlay never injects into or reads from other processes.
- Recognised speech is treated as untrusted input to the translation model (control tokens are
  stripped before prompting).

## Supported versions

Only the latest release receives fixes.
