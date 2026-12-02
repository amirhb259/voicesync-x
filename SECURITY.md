# Sicherheitsrichtlinie

## Schwachstellen melden

Bitte melden Sie Sicherheitslücken **vertraulich** über
[GitHub Security Advisories](https://github.com/amirhb259/voicesync-x/security/advisories/new) –
nicht als öffentliches Issue. Sie erhalten innerhalb von 7 Tagen eine Rückmeldung.

## Unterstützte Versionen

Sicherheitskorrekturen gibt es nur für die jeweils neueste Version.

## Sicherheitskonzept

- Läuft ausschließlich mit den Rechten des angemeldeten Benutzers; fordert nie Administratorrechte an.
- Öffnet keine Netzwerkdienste. Ausgehende Verbindungen nur zu Hugging Face (Modell-Downloads, vom
  Nutzer ausgelöst) und GitHub (Update-Prüfung, abschaltbar).
- Modelldateien sind über SHA-256 und Größe festgelegt; abweichende Dateien werden gelöscht und nie geladen.
- Updates: signiertes Manifest (ECDSA P-256) → Paket mit geprüfter SHA-256-Prüfsumme und Größe →
  Entpacken mit Zip-Slip-Schutz → Installation neben der alten Version → überwachter Start mit
  automatischer Wiederherstellung. Versionsnummern sind streng geprüft (nur `Zahl.Zahl.Zahl`),
  damit kein Pfad außerhalb des Installationsordners entstehen kann.
- Der Signaturschlüssel liegt nur als GitHub-Secret vor und ist im Release-Workflow ausschließlich
  einem einzigen Signierschritt zugänglich, in dem kein Fremdcode läuft. GitHub Actions sind auf
  Commit-SHAs festgelegt; NuGet-Pakete auf Lockfiles.
- Die Deinstallation entfernt nur eigene Dateien; der Installationsordner wird nur gelöscht, wenn er danach leer ist.
- Das Overlay greift nie in andere Prozesse ein.
- Erkannte Sprache gilt als nicht vertrauenswürdige Eingabe für das Übersetzungsmodell
  (Steuerzeichen werden entfernt; getestet gegen eingeschleuste Anweisungen).

Der vollständige Prüfbericht mit allen Befunden und Korrekturen: [docs/SECURITY-AUDIT.md](docs/SECURITY-AUDIT.md).
