<p align="center">
  <img src="assets/logo-256.png" width="88" alt="VoiceSync X Logo" />
</p>

<h1 align="center">VoiceSync X</h1>

<p align="center">
  Echtzeit-Übersetzung für Discord, Spiele und Browser – lokal auf Ihrem PC, offline und kostenlos.
</p>

<p align="center">
  <a href="https://github.com/amirhb259/voicesync-x/actions/workflows/ci.yml"><img src="https://github.com/amirhb259/voicesync-x/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/amirhb259/voicesync-x/releases/latest"><img src="https://img.shields.io/github/v/release/amirhb259/voicesync-x?label=Version" alt="Aktuelle Version"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-5e7bf2" alt="Windows 10 / 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lizenz-MIT-46b97e" alt="MIT-Lizenz"></a>
</p>

<p align="center">
  <img src="docs/images/main.png" width="320" alt="Hauptfenster" />
  &nbsp;
  <img src="docs/images/subtitles.png" width="440" alt="Untertitel-Overlay" />
</p>

<p align="center">
  <img src="docs/images/overlay-settings.png" width="250" alt="Untertitel-Einstellungen" />
  &nbsp;
  <img src="docs/images/models.png" width="250" alt="Modellverwaltung" />
  &nbsp;
  <img src="docs/images/update.png" width="300" alt="Update-Hinweis" />
</p>

VoiceSync X hört mit, was Ihr PC wiedergibt, erkennt fremdsprachige Sprache und zeigt sie als
kompakte Untertitel über Ihrem Spiel an – übersetzt von KI-Modellen, die vollständig auf Ihrem
Rechner laufen. Ein Klick oder **Strg + Alt + T** genügt. Kein Konto, keine Cloud, keine
kostenpflichtigen Dienste, keine Telemetrie.

## Funktionen

- **Ein Knopf** – Hauptfenster, Infobereich oder globales Tastenkürzel, das auch im Spiel funktioniert.
- **Erfasst, was Sie hören** – den gesamten Systemton oder nur ausgewählte Programme (Discord,
  Chrome, Edge, Firefox, ein Spiel …) per WASAPI-Prozessaufnahme.
- **Automatische Spracherkennung** – Whisper bestimmt die Sprache jedes Satzes; Sprache, die Sie
  verstehen, wird nicht übersetzt.
- **Hohe Genauigkeit, lokal** – whisper.cpp *large-v3-turbo* für die Spracherkennung, Qwen3.5
  (9B oder 4B) für die Übersetzung, abgestimmt auf Sprachchat und Gaming-Begriffe.
- **Grafikkarten-Beschleunigung** – Vulkan auf AMD, NVIDIA und Intel; automatischer CPU-Betrieb.
- **Ruhiges Overlay** – transparent, klickdurchlässig, stiehlt nie den Fokus. Standardmäßig oben
  links; Position (per Maus), Bildschirm, Schrift, Größe, Farben, Deckkraft, Zeilen und
  Anzeigedauer sind einstellbar.
- **Weicht zurück, wenn Sie antworten** – Untertitel verschwinden, sobald Sie ins Mikrofon sprechen,
  oder nach einer einstellbaren Zeit.
- **Vollbild-fähig** – funktioniert über Fenster- und randlosen Vollbild-Spielen, erkennt
  exklusives Vollbild und greift nie in Spiele ein (sicher für Anti-Cheat).
- **Sichere Updates** – Update-Prüfung in der App, eigenes Update-Overlay, kryptografisch
  signierte Updates (ECDSA P-256), automatische Wiederherstellung bei Startfehlern.

## Installation

Kurzfassung (ausführlich: [docs/INSTALLATION.md](docs/INSTALLATION.md)):

1. **`VoiceSyncX-Setup-<Version>.exe`** von der
   [aktuellen Veröffentlichung](https://github.com/amirhb259/voicesync-x/releases/latest) laden.
2. Ausführen – installiert nur für Ihr Windows-Konto, ohne Administratorrechte.
3. VoiceSync X öffnen → **Modelle** → **Ausgewählte herunterladen** (einmalig, ca. 0,8 GB
   Spracherkennung + 2,8–5,3 GB Übersetzung).
4. **Übersetzung starten** oder **Strg + Alt + T** drücken.

> Das Installationsprogramm ist (noch) nicht mit einem kostenpflichtigen Code-Signing-Zertifikat
> signiert. Windows SmartScreen kann daher beim ersten Start warnen: **Weitere Informationen →
> Trotzdem ausführen**. Prüfen Sie die Datei vorher mit `SHA256SUMS.txt` aus der Veröffentlichung:
> `Get-FileHash .\VoiceSyncX-Setup-1.1.0.exe -Algorithm SHA256`

**Voraussetzungen:** Windows 10 Version 2004 (Build 19041) oder neuer, 64 Bit. Für
GPU-Beschleunigung ein aktueller Grafiktreiber mit Vulkan (AMD, NVIDIA, Intel). 16 GB RAM empfohlen.

## Leistung

Gemessen mit den automatischen Tests dieses Repositorys an echter Sprache
(Ryzen 7 7800X3D, Radeon RX 9070 XT, Windows 11):

| Schritt | Grafikkarte (Vulkan) | Nur CPU |
|---|---|---|
| Spracherkennung, 1,5–3,5 s Satz | 280–370 ms (large-v3-turbo) | 1,5 s (small) |
| Übersetzung, ein Satz | 180–290 ms (4B) · 260–370 ms (9B) | 1,5–2,3 s (4B) |
| Satzende → Untertitel sichtbar | **0,5–0,7 s** | ca. 3,3 s |
| Arbeitsspeicher (RAM) im Betrieb | ca. 0,7 GB | ca. 3,6 GB |

Dazu kommt die einstellbare Pause am Satzende (Standard 450 ms). Eine Grafikkarte wird dringend
empfohlen. Alle Messwerte und wie man sie reproduziert: [docs/BENCHMARKS.md](docs/BENCHMARKS.md).

## Modelle und Lizenzen

| Zweck | Modell | Größe | Lizenz |
|---|---|---|---|
| Spracherkennung (Standard) | Whisper large-v3-turbo Q8 | 834 MB | MIT |
| Spracherkennung (CPU) | Whisper small / base Q8 | 252 / 78 MB | MIT |
| Übersetzung (ab 12 GB Grafikspeicher) | Qwen3.5-9B Q4_K_M | 5,3 GB | Apache-2.0 |
| Übersetzung (sonst Standard) | Qwen3.5-4B Q4_K_M | 2,8 GB | Apache-2.0 |
| Sprachaktivität (mitgeliefert) | Silero VAD | 2 MB | MIT |

Jede Modelldatei ist mit Größe und SHA-256 festgelegt und wird nach dem Download geprüft.
Nicht-kommerzielle (NLLB, Aya, Tower) und regional eingeschränkte (Hunyuan-MT) Modelle wurden
geprüft und bewusst ausgeschlossen – siehe [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

> Übersetzungen werden automatisch von einem KI-Modell erzeugt und können fehlerhaft sein.
> Verlassen Sie sich nicht in wichtigen Situationen ausschließlich darauf.

## Vollbild-Spiele und Anti-Cheat

Das Overlay ist ein gewöhnliches, klickdurchlässiges Fenster im Vordergrund. Es erscheint über
Spielen im **Fenster- und randlosen Vollbildmodus** und berührt den Spielprozess nie – keine
DLL-Injektion, keine Hooks, kein Speicherzugriff. Über **exklusivem Vollbild** lässt sich ohne
Eingriff ins Spiel nichts anzeigen; VoiceSync X erkennt diesen Modus und weist darauf hin.
Details: [docs/FULLSCREEN.md](docs/FULLSCREEN.md).

## Datenschutz

Ton, Transkripte und Übersetzungen werden nur im Arbeitsspeicher Ihres PCs verarbeitet und
standardmäßig **weder gespeichert noch übertragen**. Netzwerkzugriffe gibt es nur beim
Modell-Download (Hugging Face) und bei der Update-Prüfung (GitHub). Ausführlich:
[DATENSCHUTZ.md](DATENSCHUTZ.md). Bitte beachten Sie auch die
[Nutzungsbedingungen](NUTZUNGSBEDINGUNGEN.md) – insbesondere zur Vertraulichkeit von Gesprächen.

## Sicherheit und Updates

Veröffentlichungen enthalten `manifest.json` und `manifest.json.sig`. Die App prüft die
ECDSA-P-256-Signatur mit dem eingebauten öffentlichen Schlüssel, lädt das Paket und prüft
SHA-256-Prüfsumme und Größe gegen das signierte Manifest. Neue Versionen werden neben der alten
installiert; startet eine neue Version nicht, stellt das Startprogramm automatisch die vorherige
wieder her. Siehe [docs/UPDATES.md](docs/UPDATES.md), [SECURITY.md](SECURITY.md) und den
[Sicherheitsbericht](docs/SECURITY-AUDIT.md).

## Funktionsweise

```
 WASAPI-Aufnahme ──► 16 kHz ──► Silero VAD ──► Satz
 (System oder App)              (je Quelle)      │
                                                 ▼
 Overlay ◄── Qwen3.5 (llama.cpp, Vulkan) ◄── Filter ◄── whisper.cpp (Vulkan)
            Übersetzung in Ihre Sprache                Transkription + Spracherkennung
```

Erkennung und Übersetzung laufen parallel versetzt: Der nächste Satz wird bereits erkannt,
während der vorige übersetzt wird. Mehr in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Aus dem Quellcode bauen

Voraussetzungen: Windows 10/11 x64, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/amirhb259/voicesync-x.git
cd voicesync-x
dotnet build VoiceSyncX.sln -c Release
dotnet test tests/VoiceSyncX.Tests      # Modelltests laufen automatisch, wenn Modelle installiert sind
./build/build.ps1 -Version 1.1.0        # vollständige Veröffentlichung inkl. Installationsprogramm
```

| Pfad | Inhalt |
|---|---|
| `src/VoiceSyncX.Core` | Audioaufnahme, VAD, Whisper, Übersetzung, Pipeline, Modellverwaltung |
| `src/VoiceSyncX.App` | WPF-App: Hauptfenster, Overlay, Infobereich, Tastenkürzel, Update- und Deinstallationsfenster |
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
