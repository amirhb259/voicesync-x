<p align="center">
  <img src="assets/logo-256.png" width="96" alt="VoiceSync X logo" />
</p>

<h1 align="center">VoiceSync X</h1>

<p align="center">
  Real-time voice translation for Discord, games and the browser — on your PC, offline, free.
</p>

<p align="center">
  <a href="https://github.com/amirhb259/voicesync-x/actions/workflows/ci.yml"><img src="https://github.com/amirhb259/voicesync-x/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/amirhb259/voicesync-x/releases/latest"><img src="https://img.shields.io/github/v/release/amirhb259/voicesync-x" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-4c7dff" alt="Windows 10 / 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT license"></a>
</p>

<p align="center">
  <img src="docs/images/main.png" width="300" alt="Main window" />
  &nbsp;
  <img src="docs/images/subtitles.png" width="420" alt="Subtitle overlay" />
</p>

VoiceSync X listens to what your PC plays, detects foreign speech, translates it with local AI
models and shows it as compact subtitles over your game. One button (or **Ctrl+Alt+T**) turns it
on. No accounts, no cloud, no paid APIs, no telemetry.

## Features

- **One-button activation** — main window, tray menu or a global hotkey that works inside games.
- **Captures what you hear** — all system audio, or only selected apps (Discord, Chrome, Edge,
  Firefox, a game…) using WASAPI per-process loopback.
- **Automatic language detection** — Whisper identifies the spoken language per sentence; speech
  already in your language is ignored.
- **High-accuracy local AI** — whisper.cpp *large-v3-turbo* for speech, Qwen3.5 (9B or 4B) for
  translation, tuned for voice-chat and gaming slang.
- **GPU everywhere** — Vulkan on AMD, NVIDIA and Intel; automatic CPU fallback.
- **Clean overlay** — transparent, click-through, never steals focus. Top-left by default;
  position (drag & drop), display, font, size, colours, opacity, line count and timeout are configurable.
- **Gets out of the way** — subtitles disappear when you start replying (microphone voice
  activity) or after a timeout.
- **Fullscreen aware** — works over windowed and borderless games; detects exclusive fullscreen
  and tells you, without injecting into the game (anti-cheat safe).
- **Safe updates** — in-app update check, custom update overlay, ECDSA-signed manifests,
  SHA-256-verified packages, automatic rollback if a new version fails to start.

## Install

1. Download **`VoiceSyncX-Setup-<version>.exe`** from the
   [latest release](https://github.com/amirhb259/voicesync-x/releases/latest).
2. Run it. It installs for your user only — no administrator rights.
3. Open VoiceSync X → **Models** → **Download selected** (one time, ~0.9 GB speech + 3–6 GB translation).
4. Press **Start translating** or **Ctrl+Alt+T**.

> The installer is not Authenticode-signed yet (code-signing certificates are not free), so
> Windows SmartScreen may warn on first run: choose **More info → Run anyway**. You can verify the
> download against `SHA256SUMS.txt` in the release:
> `Get-FileHash .\VoiceSyncX-Setup-1.0.0.exe -Algorithm SHA256`

**Requirements:** Windows 10 version 2004 (build 19041) or newer, x64. For GPU acceleration a
Vulkan-capable driver (any current AMD, NVIDIA or Intel driver). 16 GB RAM recommended.

## Performance

Measured with the integration tests in this repository (`tests/VoiceSyncX.Tests`) on real audio:

| Stage | GPU · Radeon RX 9070 XT (Vulkan) | CPU · Ryzen 7 7800X3D |
|---|---|---|
| Speech recognition, 1.5–3.5 s utterance | 280–330 ms (large-v3-turbo) | 1.5 s (small) |
| Translation, one sentence | 180–270 ms (4B) · 260–370 ms (9B) | 1.5–2.3 s (4B) |
| End of sentence → subtitle on screen | **0.5–0.7 s** | ~3.3 s |

Plus the configurable end-of-sentence pause (default 450 ms) that the speech detector waits for.
A GPU is strongly recommended; CPU mode works but subtitles arrive a few seconds later.
Full results and how to reproduce them: [docs/BENCHMARKS.md](docs/BENCHMARKS.md).

## Models and licences

| Purpose | Model | Size | Licence |
|---|---|---|---|
| Speech (default) | Whisper large-v3-turbo Q8 (ggml) | 834 MB | MIT |
| Speech (CPU) | Whisper small / base Q8 | 252 / 78 MB | MIT |
| Translation (≥12 GB VRAM) | Qwen3.5-9B Q4_K_M (GGUF) | 5.3 GB | Apache-2.0 |
| Translation (default otherwise) | Qwen3.5-4B Q4_K_M (GGUF) | 2.8 GB | Apache-2.0 |
| Voice activity | Silero VAD (bundled) | 2 MB | MIT |

Every file is pinned by size and SHA-256 and verified after download. Non-commercial (NLLB, Aya,
Tower) and region-restricted (Hunyuan-MT) models were evaluated and rejected — see
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Fullscreen games and anti-cheat

The overlay is an ordinary top-most, click-through desktop window. It appears over **windowed and
borderless-fullscreen** games and never touches the game process — no DLL injection, no hooks, no
memory access — so it is invisible to anti-cheat systems. True **exclusive fullscreen** cannot be
drawn over without injecting into the game; VoiceSync X detects it and asks you to switch the game
to borderless (or to show subtitles on a second monitor). Details: [docs/FULLSCREEN.md](docs/FULLSCREEN.md).

## Privacy

- Audio, transcripts and translations are processed in memory on your PC and are **never stored or
  sent anywhere**. The session list in the main window is cleared when you stop.
- Saving transcripts to *Documents* is an explicit opt-in (off by default).
- The microphone is analysed locally for voice activity only (to hide subtitles when you reply);
  it is never recorded or transcribed.
- Network access happens only when you download a model (Hugging Face) or check for updates
  (GitHub Releases) — plain HTTPS GETs without identifiers. Update checks can be disabled.
- Diagnostic logs (`%LOCALAPPDATA%\VoiceSyncX\logs`) contain technical events only, never speech
  content, and are deleted after 7 days.

## How it works

```
 WASAPI loopback ──► resample 16 kHz ──► Silero VAD ──► utterance
 (system or per-app)                     (per source)       │
                                                            ▼
 overlay ◄── Qwen3.5 (llama.cpp, Vulkan) ◄── filter ◄── whisper.cpp (Vulkan)
            translation into your language     hallucinations   transcription + language ID
```

Recognition and translation run as two pipelined stages, so the next sentence is recognised while
the previous one is translated. More in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Updates and security

Releases publish `manifest.json` + `manifest.json.sig`. The app verifies the ECDSA P-256 signature
with the public key compiled into it, then downloads the package and checks its SHA-256 and size
against the signed manifest. New versions are installed side by side; the launcher watches the
first start and rolls back automatically if it fails. See [docs/UPDATES.md](docs/UPDATES.md) and
[SECURITY.md](SECURITY.md).

## Build from source

Requirements: Windows 10/11 x64, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/amirhb259/voicesync-x.git
cd voicesync-x
dotnet build VoiceSyncX.sln -c Release
dotnet test tests/VoiceSyncX.Tests            # unit tests; model tests run if models are installed
./build/build.ps1 -Version 1.0.0              # full release: app package, launcher, installer
```

| Path | Contents |
|---|---|
| `src/VoiceSyncX.Core` | audio capture, VAD, Whisper, translation, pipeline, model manager |
| `src/VoiceSyncX.App` | WPF app: main window, overlay, tray, hotkey, update overlay |
| `src/VoiceSyncX.Update` | manifest signing/verification, side-by-side install, rollback |
| `src/VoiceSyncX.Launcher` | `VoiceSyncX.exe`: start, health check, rollback, uninstall |
| `src/VoiceSyncX.Setup` | branded per-user installer |
| `tools/VoiceSyncX.ReleaseTool` | `vsx-release`: key generation, manifest, signing |
| `tests/VoiceSyncX.Tests` | unit, engine-integration and live-audio tests |

## Contributing

Issues and pull requests are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).

## Licence

[MIT](LICENSE). Third-party components and models: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
