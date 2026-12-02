# Änderungsprotokoll

Alle wesentlichen Änderungen an VoiceSync X. Format nach
[Keep a Changelog](https://keepachangelog.com/de/1.1.0/), Versionierung nach
[Semantic Versioning](https://semver.org/lang/de/).

## [1.2.0] - 2026-12-02

### Neu
- Komplett neue visuelle Identität „Ink & Mint“: neues Logo, tintenschwarze Flächen, ruhiger
  Mint-Akzent, gruppierte Listen statt loser Zeilen, kompakte Bedienelemente.
- Hauptfenster mit Seitenleiste (Übersicht, Audio, Untertitel, Modelle, Einstellungen) und
  sanften Seitenübergängen.
- Live-Status: pulsierender Statuspunkt, Pegelverlauf der erkannten Sprache, Messwerte für
  Erkennung, Übersetzung und Rechenweg, Tastenkürzel als Tastenkappen.
- Sprachroute „Gesprochene Sprache → Übersetzen in“ direkt auf der Übersicht.
- Live-Vorschau der Untertitel-Einstellungen (Schrift, Farben, Deckkraft, Sprachkennung, Original).
- Neu gestaltetes Untertitel-Overlay: Sprachkennung als kleines Etikett, neue Zeilen gleiten
  kurz herein, bestehende Zeilen bleiben ruhig.
- Neues Update-Overlay mit Schrittanzeige (Herunterladen → Signatur prüfen → Installieren) und
  Fortschritt in MB.
- Neues Installationsprogramm mit Schritt-Seitenleiste, neues Deinstallationsfenster, dunkles
  Menü im Infobereich.
- Jede Veröffentlichung enthält das Installationsprogramm zusätzlich unter dem festen Namen
  `VoiceSyncX-Setup.exe` – der Download-Link in der README lädt immer die neueste Version.

### Geändert
- Alle Animationen sind kurz (90–220 ms) und auf 30 Bilder pro Sekunde begrenzt; der Pegelverlauf
  läuft nur während der Übersetzung.
- Testinstallationen (`VOICESYNCX_INSTANCE`) verwenden einen eigenen Standardordner und können eine
  echte Installation weder erkennen noch verändern.

## [1.1.0] - 2026-12-02

### Neu
- Vollständig deutsche Oberfläche, Meldungen, Installations- und Deinstallationsprogramm.
- Neues, ruhiges Design: flache Zeilen statt Karten, einheitliche Typografie, dezente Übergänge.
- Eigenes Deinstallationsfenster (Modelle und Einstellungen wahlweise behalten).
- „Sprachen, die ich verstehe“: Sprache in diesen Sprachen wird nicht übersetzt.
- „Mit Windows starten“ (nur installierte Version).
- Aufnahme folgt automatisch einem Wechsel des Windows-Standardgeräts und verbindet sich nach dem
  Trennen eines Geräts neu.
- Satzfortsetzungen werden mit dem vorherigen Satz als Kontext übersetzt (bessere Übersetzung
  geteilter Sätze).

### Behoben
- Ein Fehler beim Laden eines Modells blockierte die Übersetzung bis zum Neustart der App.
- Deinstallation konnte bei ungewöhnlichem Installationsordner fremde Dateien löschen.
- Beschädigte Installationsdaten verhinderten Start und Reparatur.
- Beim Beenden während der App-Suche konnte eine Aufnahme weiterlaufen.
- Startfehler hinterließen eine unsichtbare Instanz.
- Neustart für Updates speicherte zuletzt geänderte Einstellungen nicht.
- Gleichzeitiges Schreiben von Startprogramm und App führte zu falschen Fehlermeldungen.
- Kurze echte Antworten („Thank you“, „Bye“) wurden verworfen.
- Aufnahme ausgewählter Apps: Ton eines später gestarteten Unterprozesses (z. B. Discord-Sprachprozess
  beim Betreten eines Gesprächs) konnte fehlen. Prozesse mit eigener Audiositzung haben jetzt Vorrang;
  doppelt erfasste Sprache wird erkannt und nur einmal angezeigt.
- Überlappender Hinweistext im Verschiebemodus des Overlays.
- Mehrere Ressourcenlecks in Fehlerpfaden.

### Sicherheit
- Strenge Prüfung von Versionsnummern (kein Pfad außerhalb des Installationsordners möglich).
- Signaturschlüssel im Release-Workflow von Build und Fremdcode getrennt; Actions per Commit-SHA,
  NuGet per Lockfile festgelegt.
- Unvollständige Update-Downloads werden bei jedem Fehler gelöscht; Mindest-Windows-Version wird geprüft.
- Details: [docs/SECURITY-AUDIT.md](docs/SECURITY-AUDIT.md).

## [1.0.0] - 2026-12-02

### Neu
- Echtzeit-Übersetzung von Systemton oder ausgewählten Apps (WASAPI, Prozessaufnahme).
- Silero VAD, whisper.cpp large-v3-turbo mit Spracherkennung, Qwen3.5-Übersetzung über
  llama.cpp – lokal, Vulkan (AMD/NVIDIA/Intel) mit CPU-Rückfall.
- Transparentes, klickdurchlässiges Overlay mit einstellbarer Darstellung.
- Ausblenden beim eigenen Sprechen oder nach Zeit, Erkennung von exklusivem Vollbild.
- Modellverwaltung mit fortsetzbaren, prüfsummengesicherten Downloads.
- Installationsprogramm, Startprogramm mit automatischer Wiederherstellung, signierte Updates.
