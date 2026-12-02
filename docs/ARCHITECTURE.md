# Architektur

## Prozesse

| Prozess | Aufgabe |
|---|---|
| `VoiceSyncX.exe` (Startprogramm, ca. 11 MB) | Startmenü-Ziel; startet die aktuelle Version, überwacht Updates, stellt wieder her, übergibt Deinstallationen |
| `VoiceSyncX.App.exe` (WPF, eigenständiges .NET 10) | Oberfläche, Overlay, Infobereich, Tastenkürzel, gesamte Audio-/KI-Pipeline, Deinstallationsfenster |
| `VoiceSyncX-Setup-X.Y.Z.exe` (auch als `VoiceSyncX-Setup.exe`) | Installationsprogramm mit eingebettetem Paket |

Keine Dienste, Treiber, geplanten Aufgaben oder Administratorrechte.

## Pipeline (`src/VoiceSyncX.Core/Pipeline/TranslationPipeline.cs`)

```
Aufnahme-Thread (je Quelle)     Segmentierer (je Quelle)     Erkennung              Übersetzung
WASAPI-Loopback / Prozess- ──►  Silero VAD, 32-ms-Rahmen ──►  whisper.cpp       ──►  llama.cpp (Qwen3.5) ──► UI-Thread
aufnahme / Mikrofon             Hysterese, Vorlauf,          Sprach-ID +            Prompt mit optionalem    SubtitleBoard
Abmischung + 16 kHz             Satzende / Maximallänge      Transkription,         Kontext, Bereinigung     → OverlayWindow
                                                             Halluzinationsfilter
```

- **Lebenszyklus:** Start, Stopp und Neustart sind über ein Semaphor serialisiert. Ein Neustart
  nach Einstellungsänderungen behält geladene Modelle. Ladefehler führen in den Zustand „Fehler“
  mit verständlicher Meldung.
- **Aufnahme** (`Audio/WasapiAudioSource.cs`): NAudio 3 `WasapiRecorder`. Systemmodus nimmt das
  Wiedergabegerät per Loopback auf und folgt dem Windows-Standardgerät (Geräte-Benachrichtigungen);
  getrennte Geräte werden neu verbunden. App-Modus nutzt Prozess-Loopback
  (`PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE`) je ausgewähltem Programm; alle 3 s wird nach
  neu gestarteten oder beendeten Programmen gesucht.
- **Puffer:** Alle Kanäle sind begrenzt (älteste Daten werden verworfen und protokolliert), damit der
  Speicher bei Überlast nicht wächst.
- **Resampling** (`Audio/StreamingResampler.cs`): Kaiser-gefensterter Sinc, Anti-Aliasing, Verstärkung 1.
- **Segmentierung** (`Vad/SpeechSegmenter.cs`): Silero VAD v6 auf ONNX Runtime (CPU, ein Thread,
  ca. 0,1 ms je Rahmen). Lange Monologe werden am leisesten Rahmen der letzten 1,5 s geteilt.
- **Erkennung** (`Asr/WhisperRecognizer.cs`): Whisper.net 1.9 (whisper.cpp), zuerst Vulkan, sonst
  CPU; Sprach-ID mit Wahrscheinlichkeit; auf der CPU verkürzter Audiokontext für small/base.
- **Filter** (`Asr/TranscriptFilter.cs`): entfernt bekannte Whisper-Halluzinationen (Abspanntexte,
  „Danke fürs Zuschauen“ in vielen Sprachen, Geräuschangaben, Wiederholungsschleifen); kurze Phrasen
  nur bei geringer Sicherheit.
- **Sprachfilter:** Zielsprache und „Sprachen, die ich verstehe“ werden nicht übersetzt.
- **Übersetzung** (`Translation/LlmTranslator.cs`): LLamaSharp 0.30 (llama.cpp), Qwen-ChatML ohne
  „Thinking“, niedrige Temperatur, Steuerzeichen aus dem Transkript entfernt, Ausgabe bereinigt.
  Bei Satzfortsetzungen wird der vorige Satz als Kontext mitgegeben (nur im Speicher, je Sitzung).

## Oberfläche (`src/VoiceSyncX.App`)

- `MainViewModel` bindet alle Einstellungen; Änderungen werden verzögert und atomar gespeichert und
  entweder sofort angewendet (Zielsprache, Overlay) oder lösen einen schnellen Neustart aus.
- `SubtitleBoard` (Core, ohne UI, getestet) entscheidet über sichtbare Zeilen, Zeitablauf und
  sofortiges Ausblenden beim eigenen Sprechen.
- `OverlayWindow`: siehe [FULLSCREEN.md](FULLSCREEN.md); reagiert auf Skalierungswechsel zwischen Bildschirmen.
- `HotkeyManager`: `RegisterHotKey` auf einem reinen Nachrichtenfenster.
- Einzelinstanz über benannten Mutex; Startfehler werden angezeigt und beenden den Prozess sauber.
- `UninstallWindow`: gestaltete Deinstallation, entfernt nur eigene Dateien.

## Speicherorte

| Pfad | Inhalt |
|---|---|
| `%LOCALAPPDATA%\Programs\VoiceSyncX` | installierte Anwendung |
| `%APPDATA%\VoiceSyncX\settings.json` | Einstellungen |
| `%LOCALAPPDATA%\VoiceSyncX\models` | heruntergeladene Modelle (bleiben bei Updates erhalten) |
| `%LOCALAPPDATA%\VoiceSyncX\logs` | technische Protokolle, 7 Tage, ohne Gesprächsinhalte |
| `Dokumente\VoiceSync X\Transcripts` | nur wenn Transkripte ausdrücklich aktiviert sind |
