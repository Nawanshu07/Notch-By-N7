<img src="assets/logo.png" width="96" alt="NotchX icon">

# NotchX

A desktop notch and floating island for Windows, with media controls, frosted Glass and Pure Black surfaces, and bundled Inter typography.

Based on OpenPixel / NotchPixel Deck, originally created by justnightt (https://github.com/JustNightt/OpenPixel).

## Download

[Download NotchX for Windows x64](https://github.com/Nawanshu07/NotchX/releases/latest/download/NotchX-win-x64.zip)

Extract the ZIP into a folder and run **NotchX.exe**. Open the notification-area menu to enable **Start at sign-in** or **Quit NotchX**. The download includes the app, instructions, and licenses. Releases are unsigned.

Windows 10/11 x64 with .NET Framework 4.8 is required. The app has been tested on Windows 11.

## Features

- Notch and floating Island modes, spring animations, and two surface choices, **Pure Black** and **Glass**.
- Current-track artwork, playback controls, seeking, progress styles, and synced lyrics.
- Focus timer, weather, system statistics, and reminders.
- File shelf, clipboard history, audio controls, screenshots, and color picker.
- Terminal, public GitHub contribution view, and local AI tools.
- Hides over maximized or fullscreen apps and returns over restored windows and the desktop.
- Stays out of Alt+Tab and ignores Alt+F4 when the notch has focus.

## Controls

| Action | Control |
| --- | --- |
| Expand or collapse | Click the notch or press Alt+N |
| Collapse | Esc |
| File converter | Alt+Q |
| Appearance and behavior | Settings tab |
| Exit | Right-click the notch or tray icon, then Quit NotchX |

## Build

Run `powershell -ExecutionPolicy Bypass -File .\build.ps1` from the project folder. The build uses the Windows .NET Framework compiler and Windows metadata, embeds the supplied fonts, and writes **NotchX.exe**. Quit a running copy before rebuilding.

## Data and network access

Settings, clipboard items, cached lyrics, and other app data live in `%LOCALAPPDATA%\NotchX`. Runtime data is stored outside the source repository. Weather uses Open-Meteo and IP-based location lookup when no city is configured. Lyrics use LRCLIB. The GitHub view requests public contribution data. The AI prompt tool connects to a local Ollama instance.

## License and attribution

The application source is available under [LICENSE](LICENSE). The Inter font files use the SIL Open Font License 1.1, included in [assets/fonts/LICENSE.txt](assets/fonts/LICENSE.txt). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for attribution.
