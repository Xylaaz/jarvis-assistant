# J.A.R.V.I.S. setup

Needs Windows 10 or 11, 64-bit. Nothing else has to be installed.

## Start it

1. Right-click the downloaded ZIP, choose **Properties**, tick **Unblock** if it is there, then **OK**.
2. Extract it to a folder you can write to, such as `Documents\JARVIS`.
3. Run `JARVIS.exe`. The app is not code-signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway** if you trust it.

Type `Timer for 5 seconds` and press Enter to check it works.

## Turn on voice

1. Hold the microphone button, or the talk key (**Ctrl+Alt+Space**, or the one shown in Settings) in any app. 
2. Speech recognition downloads once: 78 or 148 MB, chosen for your PC. After that it works offline.
3. Hold the key, say "Jarvis, set a timer for ten minutes", and let go.

If Windows blocks the microphone: Settings > Privacy & security > Microphone > "Let desktop apps access your microphone".

## The natural voice

JARVIS downloads its clear, human-sounding voice once (326 MB) and then speaks with it offline. Until that finishes it uses a Windows voice. To try the 10 voices, open **Settings > Voices** and press **Preview**.

## Chess

Say "Play chess", "Play chess as black" or "Play chess, hard". A board opens in Chrome and JARVIS plays against you. Click or drag pieces, or say your move: "knight to f3", "e4", "castle kingside", "take that back", "I resign".

## Questions and maths

Sums such as `15% of 240` are answered instantly. For everything else JARVIS has a built-in AI, Qwen3.5 2B, which runs on your PC with nothing to set up. It downloads once (1.3 GB), uses about 2 GB of memory while answering, and frees it after 10 quiet minutes. It is small, so check important facts, and it doesn't know today's news. To use Ollama or a hosted service instead, see **Settings > AI answers**.

## What you can say

| To do this | Say or type |
| --- | --- |
| Timers | `Set a pasta timer for 9 minutes`, `How long is left?`, `Cancel that timer` |
| Reminders | `Remind me to stretch at 5pm`, `Remind me in 20 minutes to call Sam` |
| Notes and memory | `Note: buy cables`, `Show my notes`, `Remember that I prefer tea`, `Forget tea` |
| Apps | `Open Chrome`, `Close Notepad` |
| Sound and media | `Volume 40`, `Mute`, `Next song`, `Pause` |
| PC health | `How is my PC doing?`, `How much RAM is free?`, `Battery` |
| Files | `Open Downloads`, `Find files named invoice`, `Move Downloads\a.pdf to Documents` |
| Power | `Lock my PC`, `Sleep`, `Restart`, `Shut down` |
| Minecraft | `Open my plugins folder`, `Summarize the server log` |
| Stop | `Stop`, or press Esc |

Keys: hold **Ctrl+Alt+Space** to talk, **Esc** stop, **Ctrl+M** mute, **Ctrl+H** history, **Ctrl+,** settings, **F11** fullscreen.

JARVIS acts straight away without asking. Shut down and restart wait 10 seconds first: say "cancel" to stop them. It never overwrites files or touches Windows and program folders. To get approval cards back, turn on **Settings > General > Ask before...**.

## If your PC struggles

JARVIS checks CPU threads, memory, graphics support and battery, and picks a quality level. It lowers it if drawing is slow, and stops drawing when hidden. To force it, use **Settings > General > Animation quality > Low**.

## Your data

Everything is in `%LOCALAPPDATA%\JARVIS`: settings, history, notes and the speech model. API keys are in Windows Credential Manager. To uninstall, quit from the tray icon, delete the app folder and that folder, and turn off "Start with Windows" first if you used it.

## Your own recordings

Put consented WAV files in `voices\<actor>\<cue>.wav`. The cues and scripts are in `voices\manifest.json`.
