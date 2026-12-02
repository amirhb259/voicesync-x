# Installationsanleitung

## Voraussetzungen

- Windows 10 Version 2004 (Build 19041) oder neuer, 64 Bit
- Empfohlen: Grafikkarte mit aktuellem Treiber (AMD, NVIDIA oder Intel; Vulkan ist in den Treibern enthalten)
- Freier Speicherplatz: ca. 0,4 GB für das Programm, zusätzlich ca. 3–6 GB für die Modelle
- Arbeitsspeicher: mindestens 8 GB, 16 GB empfohlen

## 1. Herunterladen und prüfen

1. Laden Sie die neueste Version direkt herunter:
   [VoiceSyncX-Setup.exe](https://github.com/amirhb259/voicesync-x/releases/latest/download/VoiceSyncX-Setup.exe).
   Dieser Link zeigt immer auf die aktuelle Veröffentlichung. Jede Veröffentlichung enthält dieselbe
   Datei zusätzlich mit Versionsnummer (`VoiceSyncX-Setup-<Version>.exe`).
2. Laden Sie aus der [aktuellen Veröffentlichung](https://github.com/amirhb259/voicesync-x/releases/latest)
   auch `SHA256SUMS.txt` herunter.
3. Optional, aber empfohlen – Prüfsumme in PowerShell vergleichen:
   ```powershell
   Get-FileHash .\VoiceSyncX-Setup.exe -Algorithm SHA256
   ```
   Der angezeigte Wert muss mit der Zeile in `SHA256SUMS.txt` übereinstimmen.

## 2. Installieren

1. `VoiceSyncX-Setup.exe` ausführen. Falls Windows SmartScreen warnt (das Programm hat
   noch kein kostenpflichtiges Code-Signing-Zertifikat): **Weitere Informationen → Trotzdem ausführen**.
2. Speicherort bestätigen (Standard: `%LOCALAPPDATA%\Programs\VoiceSyncX`) und **Installieren** klicken.
   Es werden keine Administratorrechte benötigt.

Stille Installation (z. B. für Skripte):
```powershell
.\VoiceSyncX-Setup.exe --silent [--dir "D:\Programme"] [--no-desktop] [--launch]
```
Es wird immer in einen eigenen Unterordner `VoiceSyncX` installiert; nicht leere fremde Ordner werden abgelehnt.

## 3. Einrichten

1. VoiceSync X startet auf der Seite **Modelle**. Die empfohlenen Modelle sind vorausgewählt –
   **Ausgewählte herunterladen** klicken. Die Dateien werden mit SHA-256 geprüft; ein abgebrochener
   Download wird fortgesetzt.
2. Auf der **Übersicht** die Zielsprache unter „Übersetzen in“ wählen (Standard: Sprache von Windows).
3. Optional auf der Seite **Audio**: nur bestimmte Apps erfassen, Sprachen festlegen, die nicht übersetzt
   werden sollen, und das Tastenkürzel ändern.

## 4. Verwenden

- **Übersetzung starten** im Hauptfenster, im Infobereich oder mit **Strg + Alt + T** – auch im Spiel.
- Untertitel erscheinen oben links; Position und Aussehen auf der Seite **Untertitel**.
- Spiele bitte im **Fenster- oder randlosen Vollbildmodus** spielen (siehe [FULLSCREEN.md](FULLSCREEN.md)).

## Updates

VoiceSync X prüft höchstens alle 6 Stunden auf neue Versionen (abschaltbar unter **Einstellungen**) und
zeigt dann unten rechts einen Hinweis. **Aktualisieren** lädt das signierte Paket, prüft es,
installiert es neben der aktuellen Version und startet neu. Startet die neue Version nicht, wird
die vorherige automatisch wiederhergestellt. Manuell zurück: **Einstellungen → Vorherige Version wiederherstellen**.

## Deinstallieren

**Windows-Einstellungen → Apps → Installierte Apps → VoiceSync X → Deinstallieren.**
Im Deinstallationsfenster wählen Sie, ob heruntergeladene Modelle und Einstellungen ebenfalls
gelöscht werden sollen. Entfernt werden nur Dateien von VoiceSync X.

Stille Deinstallation (behält Modelle und Einstellungen):
```powershell
& "$env:LOCALAPPDATA\Programs\VoiceSyncX\VoiceSyncX.exe" --uninstall --quiet
```

## Fehlerbehebung

| Problem | Lösung |
|---|---|
| „Modell konnte nicht geladen werden“ | Zu wenig Grafikspeicher: kleineres Übersetzungsmodell wählen oder **Nur Prozessor**. Beschädigte Datei: auf der Seite **Modelle** löschen und neu laden. |
| Keine Untertitel im Spiel | Spiel auf randloses Vollbild stellen; prüfen, ob unter **Audio** die richtige Quelle gewählt ist. |
| Untertitel verschwinden sofort | **Audio → Untertitel ausblenden, sobald ich spreche** abschalten oder ein Headset verwenden (das Mikrofon hört sonst die Lautsprecher). |
| Tastenkürzel reagiert nicht | Kombination wird von einem anderen Programm belegt – unter **Audio → Tastenkürzel** eine andere wählen. |
| Weitere Fehler | **Einstellungen → Diagnoseprotokolle** öffnen und den Inhalt (enthält keine Gesprächsinhalte) einem [Issue](https://github.com/amirhb259/voicesync-x/issues) beifügen. |
