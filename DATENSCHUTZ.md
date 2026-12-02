# Datenschutzhinweise für VoiceSync X

> **Rechtlich ungeprüfter Entwurf.** Dieser Text beschreibt die technische Funktionsweise nach
> bestem Wissen. Er wurde nicht von einer Rechtsanwältin oder einem Rechtsanwalt geprüft und ist
> keine Rechtsberatung. Stand: Version 1.1.0, Dezember 2026.

## Kurzfassung

- VoiceSync X ist eine Desktop-Anwendung, die **vollständig auf Ihrem PC** läuft.
- Es gibt **keine Konten, keine Telemetrie, keine Analyse- oder Werbedienste** und keinen Server
  der Entwickler, an den Daten gesendet werden.
- Ton, erkannte Texte und Übersetzungen werden **nur im Arbeitsspeicher** verarbeitet und
  standardmäßig **nicht gespeichert**.
- Netzwerkverbindungen entstehen nur beim **Herunterladen von Modellen** (Hugging Face) und bei der
  **Update-Prüfung** (GitHub). Die Update-Prüfung lässt sich abschalten.

## Welche Daten verarbeitet die Anwendung?

| Daten | Zweck | Speicherung |
|---|---|---|
| Wiedergegebener Ton (System oder ausgewählte Apps) | Spracherkennung und Übersetzung | Nur im Arbeitsspeicher, wenige Sekunden |
| Mikrofon (nur wenn „Ausblenden, sobald ich spreche“ aktiv ist) | Erkennen, *ob* Sie sprechen – nicht *was* | Nur im Arbeitsspeicher, Bruchteile einer Sekunde; keine Erkennung oder Übersetzung |
| Erkannte Texte und Übersetzungen | Anzeige im Overlay und im Sitzungsverlauf | Nur im Arbeitsspeicher; der Verlauf wird beim Beenden geleert |
| Transkripte (nur nach ausdrücklicher Aktivierung) | Eigene Nachlese | Textdatei unter `Dokumente\VoiceSync X\Transcripts` |
| Einstellungen | Ihre Konfiguration | `%APPDATA%\VoiceSyncX\settings.json` |
| Diagnoseprotokolle | Fehlersuche | `%LOCALAPPDATA%\VoiceSyncX\logs`, nur technische Ereignisse (keine Gesprächsinhalte), Löschung nach 7 Tagen |

Keine dieser Daten verlässt Ihren PC durch VoiceSync X.

## Netzwerkverbindungen

| Wann | Ziel | Was wird übertragen |
|---|---|---|
| Sie klicken auf „Herunterladen“ eines Modells | `huggingface.co` und dessen Datei-Server | Eine HTTPS-Anfrage für die Modelldatei. Dabei erhält der Anbieter technisch Ihre IP-Adresse sowie die Programmkennung „VoiceSyncX/Version“. |
| Update-Prüfung (automatisch höchstens alle 6 Stunden, abschaltbar, oder manuell) | `github.com` und dessen Datei-Server | Eine HTTPS-Anfrage für `manifest.json`. Dabei erhält GitHub technisch Ihre IP-Adresse und die Programmkennung. |
| Sie klicken auf einen Link (z. B. „Problem melden“) | GitHub im Browser | Wie bei jedem Webseitenaufruf |

Für die Verarbeitung durch diese Anbieter gelten deren Datenschutzerklärungen:
[Hugging Face](https://huggingface.co/privacy), [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

## Verantwortlichkeit

VoiceSync X ist freie Software, die Sie selbst auf Ihrem Gerät betreiben. Die Entwickler erhalten
keine Daten aus der Anwendung und verarbeiten keine personenbezogenen Daten der Nutzerinnen und
Nutzer. Wenn Sie die Anwendung einsetzen, um Gespräche mit anderen Personen zu übersetzen,
verarbeiten **Sie** Sprachdaten dieser Personen – siehe dazu die
[Nutzungsbedingungen](NUTZUNGSBEDINGUNGEN.md).

## Ihre Kontrolle

- Transkripte speichern: **Einstellungen → Datenschutz** (standardmäßig aus).
- Update-Prüfung: **Einstellungen → Updates** abschaltbar.
- Bei der Deinstallation können Sie Modelle und Einstellungen löschen lassen; Diagnoseprotokolle
  liegen im gleichen Ordner und werden dabei mit entfernt.
