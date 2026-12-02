# Mitwirken

Danke für Ihre Hilfe! Ein paar Regeln:

1. **Größere Änderungen vorher besprechen** – bitte zuerst ein Issue eröffnen.
2. **Bauen und testen** vor jedem Pull Request:
   ```powershell
   dotnet build VoiceSyncX.sln -c Release
   dotnet test tests/VoiceSyncX.Tests
   ```
   Modelltests laufen automatisch, wenn die Modelle installiert sind (einmalig in der App unter
   „Modelle“ laden). Live-Audio-Tests spielen Sprache über die Lautsprecher ab und laufen nur mit
   `$env:VOICESYNCX_AUDIO_TESTS = "1"`.
3. **Keine simulierten Funktionen.** Alles, was Nutzer sehen, braucht funktionierenden Code und einen Test.
4. **Lizenzen:** Nur Abhängigkeiten und Modelle, deren Lizenz die freie Weitergabe in einer
   MIT-Anwendung erlaubt (nicht „nur nicht-kommerziell“, keine Gebietsbeschränkungen).
   `THIRD_PARTY_NOTICES.md` aktualisieren und neue Modelldateien in `ModelCatalog` per SHA-256 festlegen.
5. **Lockfiles:** Paketänderungen mit `dotnet restore --force-evaluate` übernehmen und die
   `packages.lock.json`-Dateien mit einchecken.
6. **Datenschutz:** Erkannte Sprache nie protokollieren oder speichern, außer der Nutzer hat es
   ausdrücklich eingeschaltet.
7. **Sprache und Design:** Oberflächentexte auf Deutsch, in der Sie-Form. Stile aus
   `src/VoiceSyncX.App/Themes/Theme.xaml` verwenden – keine Karten, keine Effekte.
8. **Sicherheit:** Sicherheitslücken nicht als Issue melden, sondern wie in [SECURITY.md](SECURITY.md) beschrieben.
