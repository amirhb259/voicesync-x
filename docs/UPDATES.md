# Updates, Signatur und Wiederherstellung

## Dateien einer Veröffentlichung

| Datei | Zweck |
|---|---|
| `VoiceSyncX-Setup-X.Y.Z.exe` | Installationsprogramm (Erstinstallation, Reparatur) |
| `VoiceSyncX-Setup.exe` | Dieselbe Datei unter festem Namen; `releases/latest/download/VoiceSyncX-Setup.exe` liefert immer die neueste Version |
| `VoiceSyncX-X.Y.Z-win-x64.zip` | Update-Paket (vollständiger Programmordner) |
| `manifest.json` | Version, Hinweise, Paket-URL, Größe und SHA-256 |
| `manifest.json.sig` | ECDSA-P-256/SHA-256-Signatur über die exakten Bytes von `manifest.json` |
| `SHA256SUMS.txt` | Prüfsummen aller Dateien für die manuelle Kontrolle |

Die App liest `https://github.com/amirhb259/voicesync-x/releases/latest/download/manifest.json`
(und `.sig`) höchstens alle 6 Stunden (abschaltbar) oder auf Knopfdruck.

## Prüfkette

1. `manifest.json` (≤ 1 MB) und `manifest.json.sig` (≤ 64 KB) laden.
2. Signatur mit den in der App eingebauten öffentlichen Schlüsseln prüfen
   (`src/VoiceSyncX.Update/UpdateKeys.cs`). Unbekannter Schlüssel, falscher Algorithmus,
   fehlerhafte oder ungültige Signatur → abgelehnt.
3. Produkt, HTTPS-Paket-URL, Prüfsummenformat, **strenge Versionsnummer** (`Zahl.Zahl.Zahl`) und
   Mindest-Windows-Version prüfen. Nur neuere Versionen werden angeboten; Versionen, die schon
   einmal nicht starteten, nie wieder.
4. Paket laden und dabei **Größe und SHA-256** gegen das signierte Manifest prüfen. Bei jeder
   Abweichung oder jedem Fehler wird der Download gelöscht.
5. In `app-X.Y.Z.staging` entpacken (mit Zip-Slip-Schutz), prüfen, dass `VoiceSyncX.App.exe`
   enthalten ist, atomar in `app-X.Y.Z` umbenennen und als „ausstehend“ markieren.

Der private Schlüssel existiert nur als GitHub-Actions-Secret `UPDATE_SIGNING_KEY` (und in der
Offline-Sicherung der Maintainer). Im Release-Workflow sieht ihn nur ein einziger Signierschritt in
einem eigenen Job, in dem kein Fremdcode läuft. `vsx-release sign` verweigert das Signieren mit
einem Schlüssel, dem die App nicht vertraut.

## Installation nebeneinander und automatische Wiederherstellung

```
%LOCALAPPDATA%\Programs\VoiceSyncX\
  VoiceSyncX.exe     Startprogramm (Ziel der Startmenü-Verknüpfung)
  state.json         { current, previous, pending, lastRollback, badVersions } (+ state.json.bak)
  app-1.1.0\         neue Version
  app-1.0.0\         vorherige Version (für die Wiederherstellung)
  health\1.1.0.ok    schreibt die App, wenn sie einige Sekunden fehlerfrei läuft
```

Nach einem Update startet die App über das Startprogramm neu. Das Startprogramm:

- startet die ausstehende Version und wartet bis zu 60 s auf die Gesundheitsmarke;
- beendet sich der Prozess vorher mit Fehlercode, **stellt es sofort die vorherige Version
  wieder her**, markiert die fehlerhafte Version und startet die vorherige – die App erklärt danach, was passiert ist;
- wird eine ausstehende Version über zwei Starts nie gesund, wird ebenfalls wiederhergestellt;
- ist sie gesund, wird „ausstehend“ gelöscht und alles Ältere als die Vorgängerversion entfernt.

`state.json` wird dauerhaft geschrieben (Flush, atomarer Austausch, Sicherung als `.bak`). Ist sie
beschädigt, wird die Sicherung bzw. die neueste installierte Version verwendet.

Manuell: **Einstellungen → Vorherige Version wiederherstellen**.

Getestet (1.0.x und erneut für 1.1.x): Update angewendet und gesund → absichtlich defekte Version
(fehlende `VoiceSyncX.Core.dll`) → Absturz `0xE0434352` erkannt → automatische Wiederherstellung
mit Hinweis.

## Veröffentlichen

```powershell
# einmalig: Schlüsselpaar erzeugen (privater Schlüssel bleibt außerhalb des Repositorys)
dotnet run --project tools/VoiceSyncX.ReleaseTool -- keygen --private-out $HOME/.voicesyncx/update-signing-key.pem --keys-source src/VoiceSyncX.Update/UpdateKeys.cs
gh secret set UPDATE_SIGNING_KEY < $HOME/.voicesyncx/update-signing-key.pem

# je Version
#   1. Abschnitt "## [X.Y.Z]" in CHANGELOG.md ergänzen
#   2. git tag vX.Y.Z; git push origin vX.Y.Z
# .github/workflows/release.yml baut, testet, signiert und veröffentlicht.
```

### Schlüsselwechsel

Neuen öffentlichen Schlüssel in `UpdateKeys.Trusted` ergänzen (alten behalten), veröffentlichen,
danach das Secret auf den neuen privaten Schlüssel umstellen und den alten öffentlichen Schlüssel
entfernen, sobald die meisten Nutzer aktualisiert haben.

### Updates lokal testen

`VOICESYNCX_UPDATE_FEED=http://127.0.0.1:8765/` vor dem Start des Startprogramms setzen und einen
Ordner mit `manifest.json`, `manifest.json.sig` und Paket bereitstellen. Unverschlüsseltes HTTP
wird nur akzeptiert, wenn Feed und Paket-URL Loopback-Adressen sind; Signatur- und
Prüfsummenkontrolle gelten weiterhin.
