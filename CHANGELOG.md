# Änderungsprotokoll

Alle wesentlichen Änderungen an VoiceSync X. Format nach
[Keep a Changelog](https://keepachangelog.com/de/1.1.0/), Versionierung nach
[Semantic Versioning](https://semver.org/lang/de/).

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
