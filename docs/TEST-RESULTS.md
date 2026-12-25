# Test results, 25 December 2026

Built with .NET SDK 10.0.405. Tested on a Linux machine: the automated tests natively, and the packaged Windows app under Wine 9.0 with 2 CPU threads, 8 GB memory and no graphics card. Early versions also ran on a real Windows 11 PC.

## Tested in the running app

| Scenario | Result |
| --- | --- |
| Typed "timer for 5 seconds" (this path uses no network) | Countdown ran, one visible alert appeared |
| Named timer, then closing and restarting | Timer continued from its original deadline |
| Timer that ended while the app was closed | Reported as missed after restart |
| Cancel a pending file move | Source and destination unchanged |
| Approve a file move | File moved once |
| Notes, memory, PC status, open question with no AI set up | Correct replies and links |
| Mute, history drawer, all settings pages, floating orb | Displayed correctly |
| Window at 800x500, 1280x720 and 1920x1080 | Readable, orb clear of controls |

## Tested on a real Windows 11 PC (early versions)

Timers, reading volume and PC status, opening an app, Windows voice detection, push-to-talk recognition, opening the chess board, history and settings. Closing an app was requested but not confirmed.

## Tested since then, not yet on a real PC

- Natural voice: generated speech from the Windows build under Wine
- Chess: rules against published move counts, moves by click, drag and command, board opened from the app
- Instant maths
- Built-in AI: the packaged engine answered questions using a smaller test model (Qwen3 0.6B), not the 2B model it downloads
- Faster engines: speech recognition about 7 times and AI about 5 times faster than the earlier builds on the test machine
- Acting without approval cards, and cancelling a shutdown

## Not tested: needs a real Windows PC

- Microphone capture, recognition accuracy, the hold-to-talk hotkey, "Hey Jarvis", denied microphone permission
- The speech model download (the engine itself loads; the checksums match the published values)
- Changing volume, media keys, lock, sleep, restart, shut down
- Folder pickers, Windows Credential Manager, tray notifications, start with Windows, F11 fullscreen, 125-200% display scaling
- Ollama, hosted AI and ElevenLabs accounts (AI streaming was tested against a local stand-in server; ElevenLabs was not tested)

## Not built

- Live web search with sources. Jarvis offers to open the search in your browser instead.
- Partial captions while you are still speaking. The transcript appears when you release the key.
- Interrupting by voice while Jarvis is speaking in "Hey Jarvis" mode. Use the talk key or Esc.
- Human voice recordings. The folders, script and manifest are ready; replies use synthesized voices until files are added.
- An installer and code signing.

## Automated tests

```
PASS  routing: timers in many phrasings
PASS  routing: cancel, status and vague timers
PASS  routing: reminders
PASS  routing: PC control
PASS  routing: notes, memory, small talk, open questions
PASS  chess: rules match the published move counts
PASS  chess: spoken and typed moves
PASS  chess: engine finds mates and wins material
PASS  chess: a full game by voice commands, on every level
PASS  chess: board page works over HTTP and rejects other sites
PASS  no approvals: actions run at once, shutdown can still be cancelled
PASS  math: instant answers in many phrasings
PASS  wording: durations
PASS  timers: absolute deadlines, fire exactly once
PASS  timers: restart keeps running timers and reports missed ones once
PASS  conversation: set, confirm, cancel
PASS  conversation: ambiguous cancel asks one question
PASS  playback: interrupting drops queued speech for good
PASS  playback: late AI results from a cancelled turn are discarded
PASS  playback: timer alert waits while the microphone is open
PASS  cues: recording used when valid, speech when missing or damaged
PASS  cast: saved voice wins, missing voice is flagged, one shared voice works
PASS  voices: natural default, old settings move over, hand-picked voices stay
PASS  settings: role mapping survives a restart; damaged file is kept aside
PASS  approval: cancelled file move leaves everything unchanged
PASS  approval: approved move runs once; voice “yes” is not enough
PASS  approval: expires after 30 seconds
PASS  approval: invalid if the file changes meanwhile
PASS  approval: power, close and first app launch all wait
PASS  setup: plugins folder asks once, then remembers
PASS  speech text: names, versions, links and paths
PASS  streaming: clauses split without breaking numbers or code
PASS  privacy: secrets and addresses are redacted
PASS  privacy: remote AI needs opt-in and https
PASS  AI: streams from a real local HTTP server
PASS  listening: utterance ends after a pause, silence never triggers
PASS  server log: factual local summary
PASS  performance: quality follows hardware and steps down when slow
      Low: 2.4 ms of 42 ms
      Balanced: 6.1 ms of 33 ms
      High: 10.5 ms of 25 ms
PASS  performance: one orb frame fits its budget on this machine
PASS  storage: history export, delete and awkward text

40 passed, 0 failed
```
