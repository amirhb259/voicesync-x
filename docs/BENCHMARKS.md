# Messwerte

Alle Werte stammen aus den automatischen Tests in `tests/VoiceSyncX.Tests` mit den echten
Modellen und echter Sprache (JFK-Aufnahme aus whisper.cpp, Windows-Sprachausgabe und
Live-Aufnahme über WASAPI). Reproduzieren:

```powershell
dotnet test tests/VoiceSyncX.Tests --filter EngineIntegrationTests --logger "console;verbosity=detailed"
$env:VOICESYNCX_TEST_BACKEND = "cpu"      # CPU erzwingen
$env:VOICESYNCX_TEST_ASR = "whisper-small-q8"
$env:VOICESYNCX_TEST_MT  = "qwen3.5-9b-q4km"
$env:VOICESYNCX_AUDIO_TESTS = "1"         # Live-Aufnahmetests (Sprachausgabe über Lautsprecher)
$env:VOICESYNCX_PROFILE = "1"             # Speicherprofil
```

Testrechner: AMD Ryzen 7 7800X3D, 31 GB RAM, AMD Radeon RX 9070 XT 16 GB
(Adrenalin 32.0.32029), Windows 11 Build 26300, Dezember 2026.

## Grafikkarte (Vulkan)

| Schritt | Modell | Zeit |
|---|---|---|
| Spracherkennung, 1,4–3,5 s Satz | whisper large-v3-turbo Q8 | 280–370 ms |
| Spracherkennung, 11 s (JFK komplett) | whisper large-v3-turbo Q8 | 330–370 ms |
| Übersetzung, ein Satz | Qwen3.5-4B Q4_K_M | 180–290 ms |
| Übersetzung, ein Satz | Qwen3.5-9B Q4_K_M | 260–370 ms |
| Satzende → Untertitel (App, Systemton) | turbo + 9B | 543–679 ms |
| Satzende → Untertitel (Live-Test, App-Aufnahme) | turbo + 4B | 600–632 ms |
| Laden der Modelle (Treiber-Cache warm) | turbo / 9B | 0,8–4 s / 3–5,6 s |
| Laden der Modelle (erstes Mal, Shader-Kompilierung) | turbo / 4B | 19 s / 10 s |

## Nur CPU

| Schritt | Modell | Zeit |
|---|---|---|
| Spracherkennung, 1,4–2,6 s Satz | whisper small Q8 mit verkürztem Audiokontext | 1,5–1,6 s |
| Spracherkennung, 1,4–2,6 s Satz | whisper large-v3-turbo Q8 (volles Fenster) | 11,5–12,8 s |
| Übersetzung, ein Satz | Qwen3.5-4B Q4_K_M | 1,5–2,3 s |
| Satzende → Untertitel | small + 4B | ca. 3,3 s |

large-v3-turbo mit verkürztem Audiokontext wurde ebenfalls gemessen (7,9 s), erfand dabei aber
eine Phrase; der verkürzte Kontext wird deshalb nur für small/base verwendet.

## Speicher

| Messung | Ergebnis |
|---|---|
| Arbeitsspeicher, GPU-Betrieb (turbo + 4B, nach dem Laden) | 612 MB Working Set |
| Arbeitsspeicher, CPU-Betrieb (small + 4B) | 3,6 GB Working Set |
| Zugesicherter Speicher, GPU-Betrieb | ca. 4,4 GB (vom Vulkan-Treiber reserviert, nicht belegt) |
| Dauertest: 300 Übersetzungen + 150 Erkennungen | +60 MB, danach stabil |
| Verlauf über 600 Übersetzungen (je 150) | 4452 → 4449 → 4445 → 4455 MB (kein Wachstum) |
| llama.cpp mit Memory-Map (zum Vergleich) | 3,1 GB Working Set – daher bewusst ohne Memory-Map |

## Übersetzung mit Kontext (A/B, gleiche Sätze)

| Satz | ohne Kontext | mit Kontext |
|---|---|---|
| „what your country can do for you.“ nach „Ask not!“ (4B) | was kann dein Land für dich tun. | **was dein Land für dich tun kann.** |
| „She is really good at sniping.“ (4B) | Sie ist wirklich gut im Sniping. | Sie ist wirklich gut im Scharfschützen. |
| „No wait, they are coming back.“ (9B) | Nein, warte, die kommen zurück. | Nein, warten, sie kommen zurück. |

Kontext hilft bei geteilten Sätzen und schadet leicht bei unabhängigen. Er wird daher nur
verwendet, wenn ein Satz offensichtlich fortgesetzt wird (Zwangsschnitt oder Pause unter ca. 1,3 s).
Die Latenz ändert sich nicht messbar.

## Genauigkeitsprüfungen (alle bestanden)

| Prüfung | Ergebnis |
|---|---|
| JFK-Aufnahme | exakter Satz, Sprache `en` (p = 0,95–0,96) |
| Deutsche Sprache (Sprachausgabe) | exakter Satz, Sprache `de` (p = 0,99–1,00) |
| 3 s weißes Rauschen | kein Untertitel (Halluzinationsfilter) |
| EN → DE Gaming-Ansage | „Achtung, hinter dem roten Container sind zwei Gegner.“ |
| EN → DE Slang | „Rotate to B, I will flank them.“ → „Rotiert auf B, ich flankiere sie.“ |
| DE → EN mit eingeschleuster Anweisung | Anweisung übersetzt, nicht befolgt |
| Beschädigte Modelldateien | verständliche Fehlermeldung, erneuter Start möglich |
