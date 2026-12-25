# J.A.R.V.I.S.

A voice assistant for Windows 10 and 11 that runs on your own PC. C#, .NET 10, WPF.

![JARVIS main window](docs/screenshot.png)

- **Voice in and out:** hold a key and talk (whisper.cpp), with a natural neural voice (Kokoro)
- **Built-in AI:** answers questions with a small local model (Qwen3.5 2B through llama.cpp), no account needed
- **PC control:** opens and closes apps, volume, media keys, files, PC status, lock and power
- **Timers, reminders, notes and instant maths**
- **Chess:** plays against you on a board in Chrome, by mouse or voice

## Install

Download `JARVIS-Windows-x64.zip` from Releases, extract it, and run `JARVIS.exe`. It isn't code-signed, so Windows will warn you. The speech, voice and AI models (about 1.8 GB in total) download on first use. More in [docs/SETUP.md](docs/SETUP.md).

By default JARVIS acts without asking first. Shut down and restart wait 10 seconds so you can cancel. Turn on **Settings > General > Ask before...** to approve each action.

## Privacy

Settings, history, notes and models stay in `%LOCALAPPDATA%\JARVIS`. API keys go in Windows Credential Manager. Recordings are deleted right after recognition. Nothing is sent online unless you download a model, open a web search, or connect a hosted AI or voice service yourself.

## Build

With the .NET 10 SDK on Windows:

```powershell
./build.ps1 -Package C:\path\to\extracted\JARVIS
./dist/JARVIS/JARVIS.exe
```

`-Package` reuses the engines from a release ZIP. Tests only: `dotnet run --project tests/Jarvis.Tests -c Release`

```
src/Jarvis.Core    Platform-neutral logic: commands, timers, chess, maths, speech queue, orb renderer
src/Jarvis.App     Windows app: window, settings, audio, voices, AI, PC control
tests/Jarvis.Tests Self-contained tests, no packages needed
```

What has and hasn't been tested: [docs/TEST-RESULTS.md](docs/TEST-RESULTS.md). Third-party licenses: [docs/licenses](docs/licenses/README.md).

This is a fan-made project. It is not affiliated with or endorsed by Marvel or Disney.
