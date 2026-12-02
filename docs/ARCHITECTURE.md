# Architecture

## Processes

| Process | Role |
|---|---|
| `VoiceSyncX.exe` (launcher, ~11 MB trimmed single file) | Start-menu target; starts the current version, supervises updates, rolls back, uninstalls |
| `VoiceSyncX.App.exe` (WPF, self-contained .NET 10) | UI, overlay, tray, hotkey, the whole audio/AI pipeline |
| `VoiceSyncX-Setup-X.Y.Z.exe` | Installer with embedded payload |

No services, drivers, scheduled tasks or elevation.

## Pipeline (`src/VoiceSyncX.Core/Pipeline/TranslationPipeline.cs`)

```
Capture thread (per source)        Segmenter task (per source)       Recognition task          Translation task
WASAPI loopback / process  ──►     Silero VAD, 32 ms frames    ──►   whisper.cpp          ──►  llama.cpp (Qwen3.5) ──► UI thread
loopback / mic                     hysteresis, pre-roll,             language ID +             ChatML prompt,           SubtitleBoard
downmix + resample 16 kHz          end-of-speech / max length        transcription,            output cleanup           → OverlayWindow
                                                                      hallucination filter
```

- **Capture** (`Audio/WasapiAudioSource.cs`): NAudio 3 `WasapiRecorder`. System mode records the
  playback endpoint in loopback; app mode uses `AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK` with
  `PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE` per selected process (Discord's voice child
  process, browser audio services…). Apps are re-scanned every 3 s, so apps started later are
  picked up and exited ones dropped.
- **Resampling** (`Audio/StreamingResampler.cs`): streaming Kaiser-windowed sinc, anti-aliased,
  unity gain — unit-tested for frequency, duration and aliasing.
- **Segmentation** (`Vad/SpeechSegmenter.cs`): Silero VAD v6 on ONNX Runtime (CPU, single thread,
  ~0.1 ms/frame). Start at p ≥ threshold, continue while p ≥ threshold − 0.15, end after the
  configured pause; 250 ms pre-roll; long monologues are split at the least speech-like frame of
  the last 1.5 s so words are not cut.
- **Recognition** (`Asr/WhisperRecognizer.cs`): Whisper.net 1.9 (whisper.cpp) with the Vulkan
  runtime first and CPU as fallback; explicit language detection with probability, greedy decoding
  at temperature 0 with temperature fallback, no cross-utterance context (prevents runaway
  hallucinations). A warm-up decode at load time pays the GPU pipeline compilation.
- **Filtering** (`Asr/TranscriptFilter.cs`): removes Whisper's known non-speech hallucinations
  (subtitle credits, "thanks for watching" in many languages, sound annotations), low-confidence
  output on non-speech, and repetition loops.
- **Language gate**: speech in the target language (or in the ignore list) is not shown.
- **Translation** (`Translation/LlmTranslator.cs`): LLamaSharp 0.30 (llama.cpp) with Vulkan or CPU
  backend; Qwen ChatML prompt with thinking disabled, low temperature, transcript sanitised against
  chat-template injection, output cleaned of labels/quotes/notes.
- Bounded channels (drop oldest) keep latency bounded if speech arrives faster than it can be
  processed.

## UI (`src/VoiceSyncX.App`)

- `MainViewModel` binds every setting; changes are saved (debounced, atomic file replace) and
  either applied live (target language, overlay) or trigger a quick pipeline restart (devices,
  capture mode, VAD parameters).
- `SubtitleBoard` (Core, UI-independent and unit-tested) decides which lines are visible: max
  lines, timeout, immediate hide on microphone speech.
- `OverlayWindow`: see [FULLSCREEN.md](FULLSCREEN.md).
- `HotkeyManager`: `RegisterHotKey` on a message-only window.
- Single instance via a named mutex; a second start brings the window to front.

## Data locations

| Path | Contents |
|---|---|
| `%LOCALAPPDATA%\Programs\VoiceSyncX` | installed application |
| `%APPDATA%\VoiceSyncX\settings.json` | settings |
| `%LOCALAPPDATA%\VoiceSyncX\models` | downloaded models (kept across updates) |
| `%LOCALAPPDATA%\VoiceSyncX\logs` | technical logs, 7-day retention, no speech content |
| `Documents\VoiceSync X\Transcripts` | only if the user enables transcript saving |
