# Rechtliche Prüfung – Stand und offene Punkte

> **Rechtlich ungeprüft.** Diese Übersicht dokumentiert, was technisch geprüft wurde und welche
> Fragen eine fachkundige Rechtsberatung klären sollte. Sie ist keine Rechtsberatung.

## Geprüft (technisch, anhand der Primärquellen)

| Gegenstand | Ergebnis | Quelle |
|---|---|---|
| Lizenz VoiceSync X | MIT | [LICENSE](../LICENSE) |
| Whisper-Gewichte (OpenAI) | MIT; ggml-Konvertierungen `ggerganov/whisper.cpp` MIT; Modellkarten small/base auf Hugging Face als Apache-2.0 gekennzeichnet | github.com/openai/whisper, huggingface.co/api/models/… (Dezember 2026) |
| Qwen3.5-9B / 4B (Original und GGUF) | Apache-2.0, nicht zugangsbeschränkt, keine NOTICE-Datei | huggingface.co/Qwen/Qwen3.5-9B, …/Qwen3.5-4B, unsloth/…, ggml-org/… |
| Silero VAD (mitgeliefert) | MIT | github.com/snakers4/silero-vad |
| whisper.cpp, llama.cpp, Whisper.net, LLamaSharp, NAudio, ONNX Runtime, CommunityToolkit.Mvvm, .NET | MIT | jeweilige LICENSE-Dateien der Pakete |
| Mitgelieferte Hinweisdateien | ONNX-Runtime-ThirdPartyNotices, .NET-Runtime-THIRD-PARTY-NOTICES und Lizenztexte liegen im Programmordner unter `licenses\` | build/build.ps1 |
| Ausgeschlossene Modelle | NLLB, Aya, Tower (CC-BY-NC, nicht-kommerziell), Hunyuan-MT (schließt EU/UK/Südkorea aus), TranslateGemma/MiLMMT (Gemma-Bedingungen mit Fernsperr-Klausel) | Lizenzdateien der Modelle |
| Abhängigkeiten mit bekannten Schwachstellen | keine (`dotnet list package --vulnerable`, Dezember 2026) | NuGet-Advisory-Datenbank |

## Offene Fragen für eine Rechtsberatung

1. **Datenschutzhinweise und Nutzungsbedingungen** ([DATENSCHUTZ.md](../DATENSCHUTZ.md),
   [NUTZUNGSBEDINGUNGEN.md](../NUTZUNGSBEDINGUNGEN.md)) sind Entwürfe und als ungeprüft gekennzeichnet.
2. **Impressumspflicht (§ 5 DDG):** Ob für ein nicht-kommerzielles Open-Source-Projekt auf GitHub
   eine Anbieterkennzeichnung nötig ist, ist ungeklärt. Es wurde bewusst keine Anschrift veröffentlicht.
3. **Haftung:** Die MIT-Lizenz schließt Gewährleistung aus. Inwieweit dieser Ausschluss nach
   deutschem Recht (z. B. Schenkungsrecht, §§ 521, 524 BGB) wirksam ist, ist nicht geprüft.
4. **Gespräche Dritter:** Echtzeit-Übersetzung ohne Speicherung; Transkripte nur nach Aktivierung.
   Die Bewertung nach § 201 StGB, allgemeinem Persönlichkeitsrecht und DSGVO
   (Haushaltsausnahme Art. 2 Abs. 2 lit. c) ist nicht abschließend geprüft.
5. **EU-KI-Verordnung (AI Act):** VoiceSync X nutzt ein Allzweck-KI-Modell eines Drittanbieters
   lokal. Ob und welche Pflichten für die Veröffentlichung der Software entstehen (z. B.
   Transparenz nach Art. 50), ist nicht geprüft. Die App und die Dokumentation weisen darauf hin,
   dass Übersetzungen KI-generiert und fehleranfällig sind.
6. **Marken:** Namen wie Discord, Windows, AMD, NVIDIA, Intel, Whisper und Qwen werden nur
   beschreibend verwendet.

## Nicht vorhanden

- Code-Signing-Zertifikat (Authenticode) für Installationsprogramm und Programmdateien.
  Kostenlose Option für Open-Source-Projekte: SignPath Foundation (Antrag erforderlich).
