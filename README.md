<img src="assets/logo.png" width="96" alt="NotchX icon">

# NotchX

A desktop notch and floating island for Windows, with media controls, frosted Glass and Pure Black surfaces, and bundled Inter typography.

Based on OpenPixel / NotchPixel Deck, originally created by justnightt (https://github.com/JustNightt/OpenPixel).

## Download

[**Windows setup wizard**](https://github.com/Nawanshu07/NotchX/releases/latest/download/NotchX-Setup.exe) · [Portable ZIP](https://github.com/Nawanshu07/NotchX/releases/latest/download/NotchX-win-x64.zip) · [SHA-256 checksums](https://github.com/Nawanshu07/NotchX/releases/latest/download/SHA256SUMS.txt)

Requires Windows 10 version 1809 or later, or Windows 11, on x64 with .NET Framework 4.8. Releases are unsigned.

1. If NotchX is running, choose **Quit NotchX** from the system tray.
2. Run **NotchX-Setup.exe** to install for your Windows account. You can choose a folder and add a desktop shortcut. For portable use, extract the ZIP and run **NotchX.exe** instead.
3. Press **Alt+N** to expand the notch. Open the gear to customize it. Use the tray menu to enable **Start at sign-in**. If moving from a portable copy, enable this again from the installed app.

To uninstall, quit NotchX and use Windows **Settings > Apps**. Your preferences and local history are kept.

<img src="docs/appearance.png" width="660" alt="Appearance settings with the island preview, material choices and size controls">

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
| Switch tabs | Ctrl+Tab or Ctrl+Shift+Tab |
| Appearance and behavior | Settings gear |
| Exit | Right-click the notch or tray icon, then Quit NotchX |

## Build

Run the following from the repository root in 64-bit Windows PowerShell.

~~~powershell
.\build.ps1
.\.build\NotchX.exe
~~~

The build uses the Windows .NET Framework compiler and Windows metadata. It embeds the XAML, icon and Inter fonts. Only one instance can run per session.

To produce both downloads and their checksums in **dist/**, install [Inno Setup 6.3 or later in the 6.x series](https://jrsoftware.org/isdl.php) and run **.\scripts\package.ps1**.

See the [contributor guide](CONTRIBUTING.md) and [changelog](CHANGELOG.md).

## Data and network access

Settings, clipboard items, cached lyrics, and other app data live in `%LOCALAPPDATA%\NotchX`. Runtime data is stored outside the source repository. Weather uses Open-Meteo and IP-based location lookup when no city is configured. Lyrics use LRCLIB. The GitHub view requests public contribution data. The AI prompt tool connects to a local Ollama instance.

## License and attribution

NotchX is source-available under the [personal use and mandatory attribution license](LICENSE). The Inter font files use the SIL Open Font License 1.1, included in [assets/fonts/LICENSE.txt](assets/fonts/LICENSE.txt). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for attribution.
