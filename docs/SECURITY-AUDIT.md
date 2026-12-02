# Sicherheits- und Qualitätsprüfung (Version 1.1.0)

Durchgeführt im Dezember 2026 an Version 1.0.0: automatisierte Prüfungen und eine unabhängige
Code-Durchsicht (Nebenläufigkeit, Ressourcen, Absturzpfade, Sicherheit). Jeder Befund wurde in
1.1.0 behoben und, wo möglich, mit einem Regressionstest abgesichert
(`tests/VoiceSyncX.Tests/HardeningTests.cs`).

## Automatisierte Prüfungen

| Prüfung | Ergebnis |
|---|---|
| Abhängigkeiten mit bekannten Schwachstellen (`dotnet list package --vulnerable --include-transitive`) | keine |
| Geheimnisse in Git-Historie und Arbeitsbaum (private Schlüssel, Tokens) | keine |
| Veraltete Abhängigkeiten | aktualisiert (CommunityToolkit.Mvvm 8.4.2, Test-SDK 18.12.0, System.Speech 11.0.0, xUnit-Runner 4.0.1) |

## Befunde und Korrekturen

| # | Schwere | Befund | Korrektur | Test |
|---|---|---|---|---|
| 1 | hoch | Scheiterte das Laden eines Modells (z. B. zu wenig Grafikspeicher, beschädigte Datei), blieb die Pipeline im Zustand „Lädt“; jeder weitere Start tat nichts. | Laden ohne `ContinueWith`, Fehler werden mit deutscher Meldung weitergereicht, Zustand „Fehler“, erneuter Start möglich. Start/Stopp/Neustart sind serialisiert. | `Corrupt_models_end_in_error_state_and_start_can_be_retried` |
| 2 | hoch | Stille Installation mit `--dir` übernahm beliebige Ordner; die Deinstallation löschte den gesamten Ordnerinhalt rekursiv. | Installation immer in Unterordner „VoiceSyncX“; Installation in fremde, nicht leere Ordner wird abgelehnt; Deinstallation entfernt nur eigene Dateien und den Ordner nur, wenn er leer ist. | `Removes_only_own_files_and_keeps_user_files`, `Refuses_foreign_non_empty_folders_as_install_target` |
| 3 | hoch | Der Signaturschlüssel war im Release-Workflow für den gesamten Build (inkl. Fremdpaketen) sichtbar; Actions nur per Tag festgelegt. | Drei Jobs: Bauen (ohne Schlüssel), Signieren (nur eigenes Werkzeug, Schlüssel in genau einem Schritt), Veröffentlichen. Actions per Commit-SHA, `persist-credentials: false`, NuGet-Lockfiles im Locked Mode. | Workflow-Lauf |
| 4 | mittel | Beschädigte `state.json` (z. B. nach Stromausfall) blockierte Startprogramm und Installationsprogramm. | Dauerhaftes Schreiben (Flush + atomarer Austausch mit `.bak`), Rückfall auf Sicherung bzw. neueste installierte Version. | `Corrupt_state_falls_back_to_backup`, `Missing_state_recovers_newest_installed_version` |
| 5 | mittel | Versionsnummern mit Pfadbestandteilen (`1.0.1-x\..\..`) wurden für Ordnernamen akzeptiert. | Strenge Prüfung `^\d+\.\d+\.\d+$` überall, wo Versionen Pfade bilden, plus Prüfung, dass der Pfad im Installationsordner liegt. | `Strict_versions_only`, `Install_layout_rejects_path_traversal_in_versions`, `Rejects_signed_manifest_with_path_like_version` |
| 6 | mittel | Stopp während einer App-Suche konnte eine laufende Aufnahme hinterlassen (Speicherwachstum, App danach nie wieder erfasst). | Abbruchprüfung beim Registrieren neuer Quellen; begrenzte Audio-Puffer. | Live-Audio-Tests |
| 7 | mittel | Fehler beim Programmstart hinterließen eine unsichtbare Instanz, die die Einzelinstanz-Sperre hielt. | Startfehler werden angezeigt und beenden den Prozess sauber. | praktisch geprüft (ein XAML-Fehler während der Entwicklung erzeugte die Meldung und ein sauberes Prozessende) |
| 8 | mittel | Wechsel oder Trennen des Audiogeräts wurde nicht verfolgt; gespeichertes, nicht mehr vorhandenes Gerät verhinderte den Start. | Standardgerät wird verfolgt (Windows-Benachrichtigungen), automatische Wiederverbindung, Rückfall auf Standardgerät. | **nicht praktisch getestet** (am Testrechner nur ein Ausgabegerät) |
| 9 | mittel | Neustart für Updates umging das normale Beenden (Einstellungen der letzten 400 ms gingen verloren, Pipeline nicht freigegeben). | Gemeinsame Abschaltroutine vor jedem Neustart, harter Prozessende-Fallback nach 5 s. | E2E-Update-Test |
| 10 | mittel | Startprogramm und App schrieben `state.json` gleichzeitig; ein Konflikt erzeugte eine falsche Fehlermeldung. | Eindeutige Temp-Dateien, Wiederholung bei Konflikt, Fehler beim Bestätigen werden im Startprogramm abgefangen. | `Concurrent_saves_do_not_fail` |
| 11 | niedrig | Einstellungsänderungen während des Ladens gingen verloren; Neustart entlud ggf. die Modelle. | Neustart nach Abschluss nachgeholt; Neustart behält Modelle. | teilweise: Wechsel der Tonquelle während der Übersetzung live beobachtet (Neustart in ca. 1 s); Änderung *während* des Ladens nicht gezielt getestet |
| 12 | niedrig | Native Ressourcen (Sampling-Pipeline, Modellgewichte, Whisper-Factory) wurden in Fehlerpfaden nicht freigegeben. | `using`/`try` in allen Pfaden. | Speicher-Dauertest |
| 13 | niedrig | Nicht erfassbare App erzeugte alle 3 s dieselbe Warnung. | Fehlgeschlagene Prozesse werden gemerkt; jede Meldung höchstens einmal pro Minute. | – |
| 14 | niedrig | Echte Kurzantworten („thank you“, „bye“) wurden immer verworfen. | Nur noch bei geringer Erkennungssicherheit verworfen. | `Confident_short_replies_are_kept` |
| 15 | niedrig | Unvollständige Update-Downloads blieben bei Prüfsummenfehlern liegen; Mindest-Windows-Version wurde nicht geprüft; zwei Update-Fenster konnten parallel laden. | Löschen bei jedem Fehler, Prüfung der Windows-Build-Nummer, ein Update-Fenster und ein Download zur Zeit. | `Removes_partial_download_on_hash_mismatch`, `Rejects_update_for_newer_windows_build` |
| 16 | niedrig | Ordnernamen mit `%` hätten im Aufräumbefehl der Deinstallation expandiert werden können; `cmd.exe` wurde ohne vollständigen Pfad gestartet. | Aufräumen per PowerShell (voller Systempfad), alle Pfade als Umgebungsvariablen, die erst zur Laufzeit gelesen werden. | `Waits_for_the_process_then_removes_only_own_files` |
| 17 | niedrig | Tag-Name wurde ungeprüft in ein Workflow-Skript eingesetzt. | Über Umgebungsvariable übergeben und vor Verwendung geprüft. | – |

## Im End-to-End-Test gefunden und behoben

Diese Fehler fielen erst bei echten Installations-, Update- und Deinstallationsläufen auf (nicht
in den Unit-Tests). Sie sind behoben und durch neue Tests abgedeckt:

| # | Befund | Korrektur | Test |
|---|---|---|---|
| E1 | Das Startprogramm übergibt seinen Ordner mit abschließendem `\`; die neue Pfadprüfung hielt den eigenen Versionsordner deshalb für „außerhalb“, die App startete nicht. | Stammordner wird normalisiert. | `Root_with_trailing_separator_works_like_the_launcher_passes_it` |
| E2 | Der Aufräumbefehl der Deinstallation (`cmd`) wartete wegen falsch gepaarter `%`-Zeichen nicht auf das Prozessende und löschte Programmdateien der noch laufenden App. | Ersetzt durch ein PowerShell-Kommando mit `Wait-Process`. | `Waits_for_the_process_then_removes_only_own_files` (Ordnername mit `%`, `&` und Apostroph) |
| E3 | Das Deinstallationsfenster beendete den Prozess nach dem Schließen nicht (Folge von E2: fehlende Dateien beim Herunterfahren). | Ausdrückliches Beenden mit Rückfallebene. | E2E-Deinstallation |
| E4 | Nach einer automatischen Wiederherstellung wurde die defekte Version als „vorherige Version“ angeboten und ihr Ordner behalten. | Defekte Versionen sind nie Wiederherstellungsziel und werden beim nächsten gesunden Start entfernt. | `Failed_version_is_never_a_rollback_target_and_is_cleaned_up` |
| E5 | Eine Protokollzeile nach „Modelle und Einstellungen löschen“ legte den Datenordner neu an. | Protokollierung vor dem Löschen. | E2E-Deinstallation |

## End-to-End-Abnahme (1.1.0)

| Szenario | Ergebnis |
|---|---|
| Stille Installation, auch in einen Ordner mit `%` und `&` im Namen | bestanden |
| Ablehnung eines fremden, nicht leeren Ordners | bestanden |
| Update 1.1.0 → 1.1.1 über das Update-Overlay | bestanden |
| Defekte 1.1.2 → Absturz erkannt → automatische Wiederherstellung mit Hinweis | bestanden |
| **Öffentliche 1.0.0 → 1.1.0** mit dem alten 1.0-Updater, neues Startprogramm übernommen | bestanden |
| Gestaltete Deinstallation inkl. Daten; eigene Datei des Nutzers im Ordner bleibt erhalten | bestanden |
| Stille Deinstallation | bestanden |

## End-to-End-Abnahme (1.2.0)

Neues Design, unveränderte Update- und Sicherheitslogik. Alle Szenarien in einer isolierten
Testinstanz (eigener Registry-Eintrag, eigene Verknüpfungen, eigener Daten- und Installationsordner):

| Szenario | Ergebnis |
|---|---|
| Stille Installation 1.1.0 (ca. 10 s) | bestanden |
| **1.1.0 → 1.2.0** über das alte 1.1-Update-Overlay; signiertes Manifest, gesunder Start, neues Startprogramm übernommen | bestanden |
| 1.2.0 → 1.2.1 über das neue Update-Overlay mit Schrittanzeige; ältere Version aufgeräumt | bestanden |
| Wiederherstellung 1.2.1 → 1.2.0 über „Einstellungen“ | bestanden |
| Gestaltete Deinstallation (Daten behalten): Programm, Registry-Eintrag und Verknüpfungen entfernt | bestanden |
| Installation über die neue Oberfläche (Optionen → Fortschritt → Fertig → Starten), danach stille Deinstallation | bestanden |
| Testinstanz erkennt und verändert die echte Installation nicht (eigener Standardordner) | bestanden |
| Echte Übersetzung (Systemton, Grafikkarte) in der neuen Oberfläche; Modelltests (10) | bestanden |

## Bekannte Grenzen

- **Freeze-Angriff:** Wer den Update-Server kontrolliert, kann neue Versionen zurückhalten
  (aber keine alten oder fremden einspielen). Gegen das Zurückhalten hilft nur die manuelle Prüfung
  der Releases-Seite.
- **Kein Authenticode-Zertifikat:** Die Integrität der Erstinstallation lässt sich nur über
  `SHA256SUMS.txt` prüfen; spätere Updates sind kryptografisch signiert.
- **Benutzerbeschreibbarer Installationsordner:** Wie bei allen Benutzerinstallationen kann
  Schadsoftware mit Benutzerrechten Programmdateien verändern; sie hätte dann ohnehin dieselben Rechte.
- **Exklusives Vollbild:** Die Erkennung nutzt eine dokumentierte Windows-Schnittstelle und wurde mit
  einem laufenden Spiel bestätigt, das Windows als Direct3D-Vollbild meldete; über solchen Spielen
  kann das Overlay prinzipbedingt nicht erscheinen.
