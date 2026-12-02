# Drittanbieter-Hinweise

VoiceSync X steht unter der MIT-Lizenz. Die Anwendung liefert die folgenden Komponenten mit bzw.
lädt die folgenden Modelle auf Wunsch herunter. Alle erlauben die freie Weitergabe in einer
Open-Source-Anwendung. Die vollständigen Lizenz- und Hinweistexte der mitgelieferten Laufzeiten
befinden sich im Programmordner unter `licenses\`.

## Mitgelieferte Software

| Komponente | Version | Lizenz | Copyright |
|---|---|---|---|
| [whisper.cpp / ggml](https://github.com/ggml-org/whisper.cpp) (über Whisper.net-Laufzeiten) | 1.9.1 | MIT | Copyright (c) 2023-2026 The ggml authors |
| [Whisper.net](https://github.com/sandrohanea/whisper.net) | 1.9.1 | MIT | Copyright (c) 2024 sandrohanea |
| [llama.cpp / ggml](https://github.com/ggml-org/llama.cpp) (über LLamaSharp-Backends) | LLamaSharp 0.30.0 | MIT | Copyright (c) 2023-2026 The ggml authors |
| [LLamaSharp](https://github.com/SciSharp/LLamaSharp) | 0.30.0 | MIT | Copyright (c) 2023 SciSharp STACK |
| [NAudio](https://github.com/naudio/NAudio) | 3.3.0 | MIT | Copyright (c) 2020 Mark Heath |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | 1.32.0 | MIT (+ eigene Drittanbieter-Hinweise in `licenses\onnxruntime-ThirdPartyNotices.txt`) | Copyright (c) Microsoft Corporation |
| [Silero VAD](https://github.com/snakers4/silero-vad), Modell `silero_vad.onnx` | v6 | MIT | Copyright (c) 2020-present Silero Team |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | 8.4.2 | MIT | Copyright (c) .NET Foundation and Contributors |
| [.NET-Laufzeit, WPF, Windows Forms](https://github.com/dotnet/runtime) | 10.0 | MIT (+ `licenses\dotnet-runtime-THIRD-PARTY-NOTICES.txt`) | Copyright (c) .NET Foundation and Contributors |
| [Vulkan-Loader](https://github.com/KhronosGroup/Vulkan-Loader) | vom Grafiktreiber, nicht mitgeliefert | Apache-2.0 | The Khronos Group Inc. |

## Modelle (Download erst nach Ihrem Klick auf „Herunterladen“)

| Modell | Quelle | Lizenz |
|---|---|---|
| OpenAI Whisper large-v3-turbo / small / base (ggml-Konvertierungen) | [huggingface.co/ggerganov/whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp) | MIT – Copyright (c) 2022 OpenAI |
| Qwen3.5-9B (GGUF Q4_K_M) | [unsloth/Qwen3.5-9B-GGUF](https://huggingface.co/unsloth/Qwen3.5-9B-GGUF), Original [Qwen/Qwen3.5-9B](https://huggingface.co/Qwen/Qwen3.5-9B) | Apache-2.0 – Copyright (c) Alibaba Cloud |
| Qwen3.5-4B (GGUF Q4_K_M) | [ggml-org/Qwen3.5-4B-GGUF](https://huggingface.co/ggml-org/Qwen3.5-4B-GGUF), Original [Qwen/Qwen3.5-4B](https://huggingface.co/Qwen/Qwen3.5-4B) | Apache-2.0 – Copyright (c) Alibaba Cloud |

Jede Modelldatei ist in `src/VoiceSyncX.Core/Models/ModelCatalog.cs` mit Größe und SHA-256
festgelegt und wird nach dem Download geprüft. Die Modelle werden unverändert verwendet.

## Geprüft und bewusst nicht verwendet

| Modell | Grund |
|---|---|
| NLLB-200, Aya Expanse, Tower/TowerInstruct | CC-BY-NC (nur nicht-kommerziell) |
| Tencent Hunyuan-MT / HY-MT | Lizenz schließt EU, Vereinigtes Königreich und Südkorea aus |
| TranslateGemma, MiLMMT | Gemma-Bedingungen (Nutzungsbeschränkungen, Fernsperr-Klausel) |

---

### MIT-Lizenz (gilt für alle oben als MIT gekennzeichneten Komponenten)

```
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Apache License 2.0 (Qwen3.5-Modelle)

Volltext: https://www.apache.org/licenses/LICENSE-2.0 – die Modelle werden unverändert
(als quantisierte GGUF-Konvertierungen der verlinkten Repositorys) verwendet und nicht mit
VoiceSync X weitergegeben, sondern auf Wunsch direkt von Hugging Face geladen.
