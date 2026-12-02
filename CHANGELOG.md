# Changelog

All notable changes to VoiceSync X are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-12-02

### Added
- One-button (and global hotkey) real-time translation of system audio or selected apps
  (Discord, browsers, games) via WASAPI loopback / per-process loopback.
- Silero VAD speech segmentation, whisper.cpp large-v3-turbo recognition with automatic
  language identification, Qwen3.5 translation through llama.cpp — all local, Vulkan GPU
  (AMD / NVIDIA / Intel) with CPU fallback.
- Transparent, click-through, topmost subtitle overlay (top-left by default) with configurable
  position, monitor, font, size, colours, opacity, line count and timeout; drag-to-position.
- Subtitles hide when you start replying (microphone voice activity) or after a timeout.
- Exclusive-fullscreen detection with a warning (no injection, anti-cheat safe).
- Model manager with resumable downloads and pinned SHA-256 verification.
- Branded per-user installer, launcher with automatic rollback, in-app update check with a
  custom update overlay, ECDSA P-256 signed update manifests.
- No telemetry, no accounts, no conversation storage by default.
