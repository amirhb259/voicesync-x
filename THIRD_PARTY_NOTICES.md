# Third-party notices

VoiceSync X is MIT-licensed. It redistributes or downloads the following third-party components.
All of them permit free redistribution in an open-source application. License texts are linked;
each license's copyright notice is reproduced below as required.

## Bundled software (shipped inside the installer)

| Component | Version | License | Copyright |
|---|---|---|---|
| [whisper.cpp / ggml](https://github.com/ggml-org/whisper.cpp) (via Whisper.net runtimes) | 1.9.1 runtime | MIT | Copyright (c) 2023-2026 The ggml authors |
| [Whisper.net](https://github.com/sandrohanea/whisper.net) | 1.9.1 | MIT | Copyright (c) 2024 sandrohanea |
| [llama.cpp / ggml](https://github.com/ggml-org/llama.cpp) (via LLamaSharp backends) | LLamaSharp 0.30.0 | MIT | Copyright (c) 2023-2026 The ggml authors |
| [LLamaSharp](https://github.com/SciSharp/LLamaSharp) | 0.30.0 | MIT | Copyright (c) 2023 SciSharp STACK |
| [NAudio](https://github.com/naudio/NAudio) | 3.3.0 | MIT | Copyright (c) 2020 Mark Heath |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | 1.32.0 | MIT | Copyright (c) Microsoft Corporation |
| [Silero VAD](https://github.com/snakers4/silero-vad) model `silero_vad.onnx` | v6 | MIT | Copyright (c) 2020-present Silero Team |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | 8.4.0 | MIT | Copyright (c) .NET Foundation and Contributors |
| [.NET runtime / WPF / Windows Forms](https://github.com/dotnet/runtime) | 10.0 | MIT | Copyright (c) .NET Foundation and Contributors |
| [Vulkan loader](https://github.com/KhronosGroup/Vulkan-Loader) | provided by the GPU driver, not bundled | Apache-2.0 | The Khronos Group Inc. |

## Models (downloaded on first use, after you click Download)

| Model | Source | License |
|---|---|---|
| OpenAI Whisper large-v3-turbo / small / base (ggml conversions) | [huggingface.co/ggerganov/whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp) | MIT — Copyright (c) 2022 OpenAI |
| Qwen3.5-9B (GGUF Q4_K_M) | [huggingface.co/unsloth/Qwen3.5-9B-GGUF](https://huggingface.co/unsloth/Qwen3.5-9B-GGUF), original [Qwen/Qwen3.5-9B](https://huggingface.co/Qwen/Qwen3.5-9B) | Apache-2.0 — Copyright (c) Alibaba Cloud |
| Qwen3.5-4B (GGUF Q4_K_M) | [huggingface.co/ggml-org/Qwen3.5-4B-GGUF](https://huggingface.co/ggml-org/Qwen3.5-4B-GGUF), original [Qwen/Qwen3.5-4B](https://huggingface.co/Qwen/Qwen3.5-4B) | Apache-2.0 — Copyright (c) Alibaba Cloud |

Every model file is pinned by size and SHA-256 in `src/VoiceSyncX.Core/Models/ModelCatalog.cs`
and verified after download.

## Models evaluated and deliberately not used

| Model | Reason |
|---|---|
| NLLB-200, Aya Expanse, Tower/TowerInstruct | CC-BY-NC (non-commercial) |
| Tencent Hunyuan-MT / HY-MT | License excludes the EU, UK and South Korea |
| TranslateGemma, MiLMMT | Gemma Terms (use restrictions, remote-restriction clause) — not OSI-compatible |

---

### MIT License (applies to all MIT components above)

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

### Apache License 2.0 (Qwen3.5 models)

Full text: https://www.apache.org/licenses/LICENSE-2.0 — the models are used unmodified
(quantised GGUF conversions by the linked repositories).
