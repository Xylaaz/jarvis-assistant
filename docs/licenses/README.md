# Dependencies

No NuGet packages are used. Versions are pinned to exactly what was tested.

| Component | Version | Where from | License | Changed? |
| --- | --- | --- | --- | --- |
| .NET runtime and Windows Desktop runtime (`runtime/`) | 10.0.16 LTS | conda-forge repackaging of Microsoft's build | .NET Library License and third-party notices, included here | No |
| whisper.cpp (`whisper/`) | 1.x, source from PyPI pywhispercpp 1.5.1 | built with MinGW for AVX2 | MIT | Built from source |
| llama.cpp (`brain/`) | source from PyPI llama-cpp-python 0.3.38 | built with MinGW for AVX2 | MIT | Built from source |
| Qwen3.5 2B, Q4_K_M | downloaded on first use | huggingface.co/unsloth/Qwen3.5-2B-GGUF | Apache 2.0 | No |
| Microsoft Visual C++ runtime DLLs (`natural/`) | 14.44.35211 | conda-forge | Microsoft Visual C++ redistributable terms | No |
| sherpa-onnx (`natural/`) | 1.13.8 | PyPI, k2-fsa | Apache 2.0; includes eSpeak NG code under GPL 3.0 | No |
| ONNX Runtime (`natural/`) | bundled with sherpa-onnx 1.13.8 | PyPI, Microsoft | MIT | No |
| eSpeak NG pronunciation data (`natural/espeak-ng-data`) | 1.52 | PyPI espeakng-loader, github.com/espeak-ng/espeak-ng | GPL 3.0 | English only; other dictionaries removed |
| Kokoro-82M v1.0 voice model | downloaded on first use | huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX, by hexgrad | Apache 2.0 | Description fields appended; weights unchanged |
| Kokoro voices (`natural/voices.bin`) | v1.0, 10 of 54 voices | npm kokoro-js 1.2.1 | Apache 2.0 | Joined into one file |
| Whisper speech model, tiny.en or base.en | downloaded on first use | huggingface.co/ggerganov/whisper.cpp | MIT | No |
| SQLite (`winsqlite3.dll`) | part of Windows | Windows | Public domain | Not bundled |
| Windows voices, Segoe UI, Bahnschrift, Cascadia Mono, Consolas | part of Windows | Windows | Windows license | Not bundled |

If you share JARVIS with others, the GPL 3.0 terms of eSpeak NG apply to the natural voice part.
