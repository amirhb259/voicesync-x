# Benchmarks

All numbers come from the automated tests in `tests/VoiceSyncX.Tests` running the real models on
real audio (the JFK speech sample from whisper.cpp, Windows text-to-speech voices, and live WASAPI
capture). Reproduce them with:

```powershell
dotnet test tests/VoiceSyncX.Tests --filter EngineIntegrationTests --logger "console;verbosity=detailed"
$env:VOICESYNCX_TEST_BACKEND = "cpu"     # force CPU
$env:VOICESYNCX_TEST_ASR = "whisper-small-q8"
$env:VOICESYNCX_TEST_MT  = "qwen3.5-9b-q4km"
$env:VOICESYNCX_AUDIO_TESTS = "1"        # live capture tests (play speech on the speakers)
```

Test machine: AMD Ryzen 7 7800X3D, 31 GB RAM, AMD Radeon RX 9070 XT 16 GB (Adrenalin 32.0.32029),
Windows 11 build 26300, December 2026.

## GPU (Vulkan)

| Stage | Model | Time |
|---|---|---|
| Recognition, 1.4–3.5 s utterance | whisper large-v3-turbo Q8 | 280–330 ms |
| Recognition, 11 s (JFK, full) | whisper large-v3-turbo Q8 | 332 ms |
| Translation, one sentence | Qwen3.5-4B Q4_K_M | 180–270 ms |
| Translation, one sentence | Qwen3.5-9B Q4_K_M | 260–370 ms |
| End of sentence → subtitle (live app, system loopback) | turbo + 9B | 543–679 ms |
| End of sentence → subtitle (live test, per-app loopback) | turbo + 4B | 612 ms |
| Model load (warm driver cache) | turbo / 9B | 1.3–4 s / 3–5.6 s |
| Model load (first ever, shader compilation) | turbo / 4B | 19 s / 10 s |

## CPU only

| Stage | Model | Time |
|---|---|---|
| Recognition, 1.4–2.6 s utterance | whisper small Q8 + reduced audio context | 1.5–1.6 s |
| Recognition, 1.4–2.6 s utterance | whisper large-v3-turbo Q8 (full window) | 11.5–12.8 s |
| Translation, one sentence | Qwen3.5-4B Q4_K_M | 1.5–2.3 s |
| End of sentence → subtitle | small + 4B | ~3.3 s |

whisper large-v3-turbo with a reduced audio context was also measured on CPU (7.9 s) but produced
a hallucinated phrase, so the reduced context is only used for the small/base models.

## Accuracy checks (all passing)

| Check | Result |
|---|---|
| JFK sample transcription | exact sentence, language `en` (p = 0.95–0.96) |
| German speech (TTS) | exact sentence, language `de` (p = 0.99–1.00) |
| 3 s of white noise | no subtitle (hallucination filter) |
| EN → DE gaming callout | "Achtung, hinter dem roten Container sind zwei Gegner." |
| EN → DE slang | "Rotate to B, I will flank them." → "Rotiert auf B, ich flankiere sie." |
| DE → EN with injected instruction | instruction translated, not obeyed |
