<p align="center">
  <img src="assets/logo-256.png" width="76" alt="VoiceSync X Logo" />
</p>

<h1 align="center">VoiceSync X</h1>

<p align="center">
  <b>Echtzeit-Übersetzung für Discord, Spiele und Browser.</b><br />
  Lokal auf Ihrem PC – offline, kostenlos, ohne Konto.
</p>

<p align="center">
  <a href="https://github.com/amirhb259/voicesync-x/releases/latest/download/VoiceSyncX-Setup.exe">
    <img src="docs/assets/download-button.svg" width="380" alt="VoiceSync X für Windows herunterladen" />
  </a>
</p>

<p align="center">
  <sub>Windows 10 (2004+) und 11 · 64 Bit ·
  <a href="https://github.com/amirhb259/voicesync-x/releases/latest">Versionshinweise und Prüfsummen</a> ·
  <a href="https://github.com/amirhb259/voicesync-x/releases">alle Versionen</a></sub>
</p>

<p align="center">
  <a href="https://github.com/amirhb259/voicesync-x/releases/latest"><img src="https://img.shields.io/github/v/release/amirhb259/voicesync-x?label=Version&color=5ec8a8&labelColor=15171b" alt="Aktuelle Version"></a>
  <a href="https://github.com/amirhb259/voicesync-x/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/amirhb259/voicesync-x/ci.yml?branch=main&label=Build&labelColor=15171b" alt="Build"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lizenz-MIT-5ec8a8?labelColor=15171b" alt="MIT-Lizenz"></a>
  <img src="https://img.shields.io/badge/Telemetrie-keine-5ec8a8?labelColor=15171b" alt="Keine Telemetrie">
</p>

<p align="center">
  <img src="docs/images/overview.png" width="760" alt="VoiceSync X – Übersicht während einer Übersetzung" />
</p>

---

VoiceSync X hört mit, was Ihr PC wiedergibt, erkennt fremdsprachige Sprache und blendet die
Übersetzung als kompakte Untertitel über Ihrem Spiel ein. Spracherkennung und Übersetzung laufen
vollständig auf Ihrem Rechner – ein Klick oder **Strg + Alt + T** genügt.

## Auf einen Blick

| | |
|---|---|
| **Ein Knopf** | Start und Stopp im Fenster, im Infobereich oder per globalem Tastenkürzel – auch im Spiel. |
| **Hört, was Sie hören** | Gesamter Systemton oder nur ausgewählte Programme (Discord, Browser, ein Spiel) per WASAPI-Prozessaufnahme. |
| **Erkennt die Sprache selbst** | Whisper bestimmt die Sprache jedes Satzes. Sprachen, die Sie verstehen, bleiben unübersetzt. |
| **Schnell und genau** | whisper.cpp *large-v3-turbo* und Qwen3.5 (9B/4B) – Untertitel ca. 0,5–0,7 s nach Satzende (Grafikkarte). |
| **Jede Grafikkarte** | Vulkan auf AMD, NVIDIA und Intel; automatischer Rückfall auf die CPU. |
| **Ruhiges Overlay** | Transparent, klickdurchlässig, stiehlt nie den Fokus. Position, Bildschirm, Schrift, Farben, Deckkraft und Anzeigedauer frei wählbar. |
| **Weicht, wenn Sie antworten** | Untertitel verschwinden, sobald Sie ins Mikrofon sprechen – oder nach einer einstellbaren Zeit. |
| **Anti-Cheat-sicher** | Kein Eingriff in Spiele: keine Injektion, keine Hooks. Exklusives Vollbild wird erkannt und erklärt. |
| **Sichere Updates** | Signierte Updates (ECDSA P-256) mit eigenem Update-Overlay und automatischer Wiederherstellung. |
| **Privat** | Keine Cloud, keine Telemetrie, kein Konto. Gespräche werden standardmäßig nicht gespeichert. |

## Ansichten

<table>
  <tr>
    <td width="50%"><img src="docs/images/overlay-settings.png" alt="Untertitel-Einstellungen mit Live-Vorschau" /></td>
    <td width="50%"><img src="docs/images/models.png" alt="Modellverwaltung" /></td>
  </tr>
  <tr>
    <td><sub><b>Untertitel</b> – Aussehen mit Live-Vorschau, Position per Maus.</sub></td>
    <td><sub><b>Modelle</b> – einmal laden, mit SHA-256 geprüft, danach offline.</sub></td>
  </tr>
  <tr>
    <td><img src="docs/images/audio.png" alt="Audio-Einstellungen" /></td>
    <td><img src="docs/images/setup.png" alt="Installationsprogramm" /></td>
  </tr>
  <tr>
    <td><sub><b>Audio</b> – Tonquelle, Sprachen, die Sie verstehen, Ausblenden beim Sprechen.</sub></td>
    <td><sub><b>Installation</b> – ohne Administratorrechte, in unter einer Minute.</sub></td>
  </tr>
</table>

<p align="center">
  <img src="docs/images/subtitles.png" width="560" alt="Untertitel-Overlay mit Sprachkennung" />
  &nbsp;
  <img src="docs/images/update.png" width="300" alt="Update-Overlay" />
</p>

## Systemanforderungen

| | Mindestens | Empfohlen |
|---|---|---|
| **Betriebssystem** | Windows 10 Version 2004 (Build 19041), 64 Bit | Windows 11 |
| **Grafikkarte** | – (läuft auch nur mit der CPU) | AMD, NVIDIA oder Intel mit aktuellem Treiber (Vulkan); ab 12 GB Grafikspeicher wird das größere Übersetzungsmodell gewählt |
| **Prozessor** | 64-Bit-Prozessor | 8 Kerne, wenn ohne Grafikkarte übersetzt wird |
| **Arbeitsspeicher** | 8 GB | 16 GB |
| **Speicherplatz** | ca. 0,4 GB Programm + 3,1 GB Modelle (CPU: small + 4B) | ca. 0,4 GB Programm + 6,1 GB Modelle (Grafikkarte: turbo + 9B) |
| **Internet** | nur für den einmaligen Modell-Download und die Update-Prüfung | |

## Installation

1. **[VoiceSyncX-Setup.exe herunterladen](https://github.com/amirhb259/voicesync-x/releases/latest/download/VoiceSyncX-Setup.exe)**
   – der Link liefert immer die neueste Version.
2. **Ausführen.** Installiert wird nur für Ihr Windows-Konto, ohne Administratorrechte, Dienste
   oder Treiber. Eine vorhandene Version wird aktualisiert und bleibt als Wiederherstellung erhalten.
3. **Modelle laden.** VoiceSync X öffnen → **Modelle** → **Ausgewählte herunterladen**
   (einmalig; die passende Auswahl für Ihren PC ist vorbelegt).
4. **Loslegen.** **Übersetzung starten** klicken oder **Strg + Alt + T** drücken.

> **Windows SmartScreen:** Das Installationsprogramm ist nicht mit einem kostenpflichtigen
> Code-Signing-Zertifikat signiert. Beim ersten Start kann daher „Der Computer wurde durch Windows
> geschützt“ erscheinen: **Weitere Informationen → Trotzdem ausführen**. Prüfen Sie die Datei
> vorher mit `SHA256SUMS.txt` aus der [Veröffentlichung](https://github.com/amirhb259/voicesync-x/releases/latest):
>
> ```powershell
> Get-FileHash .\VoiceSyncX-Setup.exe -Algorithm SHA256
> ```

Unbeaufsichtigte Installation, Deinstallation und Fehlerbehebung:
[docs/INSTALLATION.md](docs/INSTALLATION.md).

## Leistung

Gemessen mit den automatischen Tests dieses Repositorys an echter Sprache
(Ryzen 7 7800X3D, Radeon RX 9070 XT, Windows 11):

| Schritt | Grafikkarte (Vulkan) | Nur CPU |
|---|---|---|
| Spracherkennung, Satz von 1,5–3,5 s | 280–370 ms (large-v3-turbo) | 1,5 s (small) |
| Übersetzung, ein Satz | 180–290 ms (4B) · 260–370 ms (9B) | 1,5–2,3 s (4B) |
| Satzende → Untertitel sichtbar | **0,5–0,7 s** | ca. 3,3 s |
| Arbeitsspeicher (RAM) im Betrieb | ca. 0,7 GB | ca. 3,6 GB |

Dazu kommt die einstellbare Pause am Satzende (Standard 450 ms). Die Oberfläche begrenzt alle
Animationen auf 30 Bilder pro Sekunde; der Pegelverlauf läuft nur während der Übersetzung.
Details und Reproduktion: [docs/BENCHMARKS.md](docs/BENCHMARKS.md).

## Modelle und Lizenzen

| Zweck | Modell | Größe | Lizenz |
|---|---|---|---|
| Spracherkennung (Grafikkarte) | Whisper large-v3-turbo Q8 | 834 MB | MIT |
| Spracherkennung (CPU) | Whisper small / base Q8 | 252 / 78 MB | MIT |
| Übersetzung (ab 12 GB Grafikspeicher) | Qwen3.5-9B Q4_K_M | 5,3 GB | Apache-2.0 |
| Übersetzung (sonst) | Qwen3.5-4B Q4_K_M | 2,8 GB | Apache-2.0 |
| Sprachaktivität (mitgeliefert) | Silero VAD | 2 MB | MIT |

Jede Modelldatei ist mit Größe und SHA-256 festgelegt und wird nach dem Download geprüft.
Nicht-kommerzielle (NLLB, Aya, Tower) und regional eingeschränkte (Hunyuan-MT) Modelle wurden
geprüft und bewusst ausgeschlossen – siehe [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

> Übersetzungen werden automatisch von einem KI-Modell erzeugt und können fehlerhaft sein.
> Verlassen Sie sich in wichtigen Situationen nicht ausschließlich darauf.

## Vollbild-Spiele und Anti-Cheat

Das Overlay ist ein gewöhnliches, klickdurchlässiges Fenster im Vordergrund. Es erscheint über
Spielen im **Fenster- und randlosen Vollbildmodus** und berührt den Spielprozess nie. Über
**exklusivem Vollbild** lässt sich ohne Eingriff ins Spiel nichts anzeigen – VoiceSync X erkennt
diesen Modus und weist darauf hin. Details: [docs/FULLSCREEN.md](docs/FULLSCREEN.md).

## Datenschutz

Ton, Transkripte und Übersetzungen werden nur im Arbeitsspeicher Ihres PCs verarbeitet und
standardmäßig **weder gespeichert noch übertragen**. Netzwerkzugriffe gibt es nur beim
Modell-Download (Hugging Face) und bei der Update-Prüfung (GitHub). Ausführlich:
[DATENSCHUTZ.md](DATENSCHUTZ.md) und [Nutzungsbedingungen](NUTZUNGSBEDINGUNGEN.md).

## Sicherheit und Updates

Jede Veröffentlichung enthält ein signiertes `manifest.json`. Die App prüft die
ECDSA-P-256-Signatur mit dem eingebauten öffentlichen Schlüssel, lädt das Paket und vergleicht
SHA-256 und Größe mit dem Manifest. Neue Versionen werden neben der alten installiert; startet
eine neue Version nicht, stellt das Startprogramm automatisch die vorherige wieder her.
Mehr: [docs/UPDATES.md](docs/UPDATES.md), [SECURITY.md](SECURITY.md),
[Sicherheitsbericht](docs/SECURITY-AUDIT.md).

## Funktionsweise

```
 WASAPI-Aufnahme ──► 16 kHz ──► Silero VAD ──► Satz
 (System oder App)              (je Quelle)      │
                                                 ▼
 Overlay ◄── Qwen3.5 (llama.cpp, Vulkan) ◄── Filter ◄── whisper.cpp (Vulkan)
            Übersetzung in Ihre Sprache                Transkription + Spracherkennung
```

Erkennung und Übersetzung laufen versetzt: Der nächste Satz wird bereits erkannt, während der
vorige übersetzt wird. Mehr in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Aus dem Quellcode bauen

Voraussetzungen: Windows 10/11 x64, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/amirhb259/voicesync-x.git
cd voicesync-x
dotnet build VoiceSyncX.sln -c Release
dotnet test tests/VoiceSyncX.Tests      # Modelltests laufen automatisch, wenn Modelle installiert sind
./build/build.ps1 -Version 1.2.0        # vollständige Veröffentlichung inkl. Installationsprogramm
```

| Pfad | Inhalt |
|---|---|
| `src/VoiceSyncX.Core` | Audioaufnahme, VAD, Whisper, Übersetzung, Pipeline, Modellverwaltung |
| `src/VoiceSyncX.App` | WPF-App: Designsystem, Hauptfenster, Overlay, Infobereich, Update- und Deinstallationsfenster |
| `src/VoiceSyncX.Update` | Signaturprüfung, Installation nebeneinander, Wiederherstellung, Deinstallation |
| `src/VoiceSyncX.Launcher` | `VoiceSyncX.exe`: Start, Startüberwachung, Wiederherstellung |
| `src/VoiceSyncX.Setup` | Installationsprogramm |
| `tools/VoiceSyncX.ReleaseTool` | `vsx-release`: Schlüssel, Manifest, Signatur |
| `tests/VoiceSyncX.Tests` | Unit-, Modell-, Live-Audio- und Speichertests |

## Mitwirken

Fehlerberichte und Pull Requests sind willkommen – siehe [CONTRIBUTING.md](CONTRIBUTING.md).

## Lizenz

[MIT](LICENSE). Drittanbieter-Komponenten und Modelle: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
Rechtliche Hinweise und offene Punkte: [docs/RECHTLICHES.md](docs/RECHTLICHES.md).
