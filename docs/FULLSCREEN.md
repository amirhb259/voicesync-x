# Vollbild-Spiele: was funktioniert, was nicht, und warum

## Übersicht

| Darstellungsmodus des Spiels | Untertitel sichtbar? | Wie |
|---|---|---|
| Fenster | Ja | Fenster im Vordergrund, vom Desktop-Fenstermanager (DWM) zusammengesetzt |
| Randlos / „Fenster-Vollbild“ | Ja | Wie oben – DWM setzt den Desktop weiterhin zusammen |
| DX11/DX12 „exklusiv“ mit Windows-Vollbildoptimierungen (Standard unter Windows 10/11) | In den meisten Spielen ja | Windows betreibt diese intern als randlose Flip-Model-Fenster |
| Echtes exklusives Vollbild (D3D9 exklusiv, Vollbildoptimierung aus, manche Vulkan/OpenGL-Titel) | Nein – die App zeigt einen Hinweis | Erfordert Injektion (abgelehnt, siehe unten) |

## So funktioniert das Overlay

`OverlayWindow` ist ein normales Windows-Fenster mit:

- `WS_EX_LAYERED` (Transparenz je Pixel), `WS_EX_TRANSPARENT` (Mausklicks gehen hindurch),
  `WS_EX_NOACTIVATE` (nimmt dem Spiel nie den Fokus), `WS_EX_TOOLWINDOW` (kein Eintrag in Taskleiste/Alt-Tab);
- `HWND_TOPMOST`, alle 1,5 s erneut gesetzt, solange Text sichtbar ist;
- **vollständig ausgeblendet** (nicht nur transparent), wenn kein Text angezeigt wird – so kann das
  Spiel wieder direkt ohne Zusammensetzung dargestellt werden; ein sichtbares Fenster darüber kostet
  höchstens ein Bild Latenz, solange Untertitel sichtbar sind;
- optional `WDA_EXCLUDEFROMCAPTURE`, damit die Untertitel nicht in Streams oder Aufnahmen erscheinen.

Es gibt keinen Eingriff in den Spielprozess: keine DLL-Injektion, kein `SetWindowsHookEx`, kein
Lesen oder Schreiben von Spielspeicher, keine Hooks in Grafikschnittstellen. Es ist dieselbe Art
Fenster wie eine Notiz oder die Lautstärkeanzeige von Windows – Anti-Cheat-Systeme (Easy
Anti-Cheat, BattlEye, Vanguard, VAC, FACEIT) haben nichts zu beanstanden.

## Untersuchung: Anzeige über echtem exklusivem Vollbild

Im exklusiven Modus gehört dem Spiel die Bildausgabe; der Fenstermanager setzt keine anderen
Fenster darüber. Geprüfte Wege:

1. **In das Spiel injizieren und `Present`/`vkQueuePresentKHR` abfangen** – so arbeiten die
   Overlays von Steam, Discord, RTSS und Grafiktreibern. Abgelehnt: Kernel-Anti-Cheats blockieren
   oder melden fremde Module; Konten der Nutzer wären gefährdet. VoiceSync X wird das nie tun.
2. **Xbox Game Bar Widget** – benötigt eine als MSIX verpackte UWP-Begleit-App und erscheint
   ebenfalls nicht über echtem exklusivem Vollbild. Kein Gewinn für diesen Fall.
3. **Windows-Vollbildoptimierungen** – Windows 10/11 betreiben die meisten DX11/DX12-Spiele im
   „exklusiven Vollbild“ automatisch als randlose Fenster. Das Overlay funktioniert dort ohne Zutun.
   Wer die Optimierung in den Kompatibilitätseinstellungen eines Spiels abgeschaltet hat, kann sie
   wieder einschalten.
4. **Zweiter Bildschirm** – auf der Seite „Untertitel“ lässt sich jeder Bildschirm wählen; das funktioniert
   mit jedem Darstellungsmodus.

**Entscheidung:** 3 und 4 unterstützen, echtes exklusives Vollbild erkennen und darauf hinweisen.
Die Erkennung nutzt `SHQueryUserNotificationState() == QUNS_RUNNING_D3D_FULL_SCREEN` (eine
dokumentierte Shell-Funktion, die nur den Benachrichtigungszustand liest) und zeigt einen Hinweis
im Programm und im Infobereich.

**Teststand:** Das Overlay wurde über Fenster- und randlosen Inhalten unter Windows 11 geprüft.
Die Erkennung wurde im Dezember 2026 (Version 1.2.0) mit einem laufenden Spiel bestätigt, das
Windows als Direct3D-Vollbild meldete (`QUNS_RUNNING_D3D_FULL_SCREEN`): Der Hinweis erschien wie
vorgesehen, das Spiel wurde dabei weder berührt noch in den Hintergrund gedrängt. Weitere
Rückmeldungen zu einzelnen Spielen sind willkommen.
