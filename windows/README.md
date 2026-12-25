# OsmoDive for Windows (early)

OsmoDive is a Mac app first. This folder holds the Windows version, which is newer and does less.

- `src/OsmoDive.Core`: the shared rules ported from the Mac (steps, the router, safety, prompts, the Claude session). It has its own tests.
- `src/OsmoDive.App`: the Windows app (WPF). It reads the screen with UI Automation and acts with real mouse and keyboard input.
- `tests/OsmoDive.WindowsCheck`: a functional check on a real Windows desktop, run in CI after the smoke test (`ci/smoke.ps1`). Through the app's own code it opens Notepad, reads it, types and presses keys (and checks a held modifier never leaks), then installs Parakeet and Whisper and turns a spoken test sentence into text. It prints PASS or FAIL per check with timings and exits non-zero on a failure. Output: the `check` folder of the smoke artifact.

## What works

- The first start opens a welcome window: the AI, the microphone, the talk key, the typed-box hotkey and speech setup, each with its state and a fix.
- Hold right Ctrl, speak, let go. Settings also offer right Alt, the Copilot key, Caps Lock and an Other key list with F13 to F24. Speech becomes text on this PC with Parakeet (Whisper is optional). Audio never leaves it. A quick right Ctrl shortcut (such as right Ctrl+C) never shows the pill.
- Ctrl+Alt+Space (Ctrl+Space and others in settings), or the tray icon, opens a box to type a request. If another app holds the combo, the next free one is used and settings say which.
- Open apps from the Start menu and the Microsoft Store, home folders, and websites in the default browser.
- Click controls by number or name, type text, press keys and shortcuts, scroll, read the text in the front window.
- Ask before risky steps (the default), or Never ask. Password fields and dangerous commands are refused in both.
- Hands-free, from the tray menu or settings: just talk, and a pause ends each request. "Stop" stops the work, "stop listening" switches it off. It can answer to its name only. It never answers Yes for you, pauses while another app records (such as a call), and goes off after 30 quiet minutes, on lock and on sleep. It starts off each time.
- Any click or key press by you stops it. So does saying stop, locking the PC, or sleep.
- A pill at the bottom of the screen shows what it does. It stays on one screen for a whole request and is left out of screenshots and screen recordings.
- Problems are written to `%LOCALAPPDATA%\OsmoDive\logs\app.log` (what failed and where, never what you said or typed). The tray menu has Open logs.
- Timings of each request (speech, screen reads, Claude, first action), never your words, are written to `timings.jsonl` in the same folder.
- Anonymous usage data is **off** in this fork, because it would go to the original project's PostHog account. "Share anonymous usage data" in settings turns it on. It never holds your words, speech, screen, app names or files; `src/OsmoDive.Core/Analytics.cs` lists every event.

## What comes later

- Pictures of the screen (see, point), the window list, moving between windows, slow scrolling, going back to an earlier request.
- More than one request at a time. For now one runs and up to five wait.
- Plans that start while you are still talking.
- In hands-free: starting before you finish the sentence, and holding still while you talk during a request.
- ChatGPT and API keys. For now the Claude plan and local models work.

Apps that run as administrator are out of reach: Windows blocks a normal app from controlling them, and OsmoDive says so.

## Install and update

There is no release of this fork yet, so build the installer once (see [Build](#build)) and run `OsmoDive-Setup-x64.msi`. It installs for you only, needs no administrator and no .NET, adds OsmoDive to the Start menu and starts it. A newer installer replaces the old version. Uninstall it in Windows Settings, Apps. The installer is not signed, so SmartScreen may warn: choose More info, then Run anyway.

Update checks are **off** in this fork. "Check for updates once a day" in settings turns them on, but those updates are the [original project's releases](https://github.com/shreyvaughn/osmodive/releases) and replace this build. Settings and speech models live in `%APPDATA%` and `%LOCALAPPDATA%`, so replacing the app keeps them.

## Requirements

- Windows 10 version 2004 or later, or Windows 11. x64 or ARM64.
- Only for a build without the installer: .NET 10 Desktop Runtime, 10.0.16 or later: https://dotnet.microsoft.com/download/dotnet/10.0
- One AI: a Claude plan or a local model.
- For the Claude plan: Claude Code for Windows, signed in. In PowerShell run `irm https://claude.ai/install.ps1 | iex`, then run `claude` once and sign in. OsmoDive also finds a WinGet install, and an npm install when its package holds the native `claude.exe`. It never runs `claude.cmd`. Claude Code may need Git for Windows; OsmoDive passes the usual Git Bash path to it.
- For a local model: [Ollama](https://ollama.com) or LM Studio, running on this PC. For Ollama run `ollama pull qwen3.5:9b` (6.6 GB, for a graphics card with 8 GB; `qwen3.5:4b` is 3.3 GB). Then choose Ollama under AI in settings. What you say and what is on screen stays on the PC. A small model makes more mistakes than Claude, so keep "Ask before risky steps" on.
- A microphone that desktop apps may use (Windows Settings, Privacy, Microphone).
- Speech: Parakeet is the default (about 482 MB). It runs on the PC and is set up from the welcome window or settings. Whisper is optional and a smaller download. The talk key never downloads anything.

## Build

Needs the .NET 10 SDK pinned in `global.json`. It builds on a Mac too, but only runs on Windows.

```
cd windows
dotnet build -c Release
dotnet test -c Release
dotnet publish src/OsmoDive.App -c Release -r win-x64 --self-contained false -o out/win-x64
dotnet publish src/OsmoDive.App -c Release -r win-arm64 --self-contained false -o out/win-arm64
```

Run `OsmoDive.exe` from the output folder. It lives in the notification area.

The installer, in `installer/bin/Release/OsmoDive-Setup-x64.msi`:

```
dotnet build installer -c Release
```

The version comes from the `VERSION` file at the top of the repository. `ci/installer.ps1` tests the installer on a PC where OsmoDive is not installed: install, start, update while it runs, uninstall.

The functional check runs on Windows only and takes over the keyboard for a minute. It downloads the speech models into `%LOCALAPPDATA%\OsmoDive\models` (skip them with `--no-speech` or `--no-whisper`; `--no-desktop` leaves the keyboard alone):

```
dotnet publish tests/OsmoDive.WindowsCheck -c Release -r win-x64 --self-contained false -o out/check-bin
out/check-bin/OsmoDive.WindowsCheck.exe --out out/check
```

## Manual test checklist

Use a Windows PC, or a Windows 11 ARM VM in Parallels or UTM. Check each one:

1. Start OsmoDive for the first time. The tray icon shows and the dark welcome window opens. It says "Claude Code for Windows, signed in" and finds the microphone.
2. In the welcome window press Set up Parakeet speech. Watch the download, check, unpack and load stages until it says "Parakeet speech is on.", then press Done. Cancel and press it again: the download resumes. Start OsmoDive again: no welcome window.
3. Hold right Ctrl, say "open notepad", let go. Notepad opens.
4. Say "type hello from OsmoDive". The text appears in Notepad.
5. Open Settings, then say "click Bluetooth and devices". It clicks the control with that name.
6. In a long web page, say "scroll down". The page moves.
7. In an email or chat, ask it to send a message. It asks first; press No. Nothing is sent.
8. Start a longer request, then click anywhere. It stops and the pill says Stopped. A click on the taskbar does not stop it.
9. Press Ctrl+Alt+Space, type "open calculator", press Enter. Calculator opens. Do the same from the tray menu.
10. Start a request, then lock the PC with Win+L. After unlock nothing is running.
11. Open an app as administrator and ask OsmoDive to use it. It says Windows blocks it.
12. Take a screenshot while the pill shows. The pill is not in it.
13. With Notepad in front, press right Ctrl+C quickly. No pill shows and nothing is recorded.
14. Hold right Ctrl while a request is typing. Typing waits until you let go and never sends Ctrl+ keys.
15. Start OsmoDive a second time. The settings of the running one come to the front.
16. Choose right Alt as the talk key, talk with it in Notepad. The menu bar does not open.
17. Open the tray menu, Open logs. The folder with `app.log` opens.
