# Sapa

*Sapa* is Indonesian for "to greet". It's a little helper that lives at the top of your Windows
screen, a notch in the style of a phone's "dynamic island".

- **Music:** now playing, album art, a live equalizer, a seek bar, and synced lyrics (from LRCLIB,
  your own `.lrc` files, or Auto-sync)
- **Pop-ups:** volume, charging and low battery, finished downloads, new screenshots, camera/mic in use, bad air quality
- **Pages:** Music, Lyrics, Pomodoro timer, Weather (with air quality), Today (with an optional
  second clock and exchange rate), System, and a Shelf to park files on
- Matches your wallpaper's colours (Wallpaper Engine supported), has an optional glass look, and
  hides during full-screen apps

Status: **0.9 pre-release**, tested on one Windows 11 laptop so far.

**Free and open source** under the [MIT License](LICENSE): no ads, no account, no tracking
(see [PRIVACY.md](PRIVACY.md)). If Sapa makes your day a little nicer, donations are welcome but never
required.

## Build

Needs only Windows (the C# compiler for .NET Framework 4.8 ships with it):

```powershell
.\build.ps1          # -> out\Sapa.exe
```

## Installer

```powershell
.\installer\build-setup.ps1   # -> out\Sapa-Setup-<version>.exe  (needs Inno Setup 6)
```

`Sapa-Setup.exe` installs for the current user (no administrator rights) into
`%LOCALAPPDATA%\Programs\Sapa`, adds a Start menu entry and sets up the startup task. Uninstall from
**Settings > Apps > Installed apps > Sapa**: it also removes the startup task, Sapa's settings and caches,
and restores the Windows accent colour if Sapa changed it.

`installer\test-setup-roundtrip.ps1` installs, uninstalls and reinstalls, checking each step (it backs up
and restores your Sapa data folder).

Lyrics Auto-sync downloads its engine (whisper.cpp + the Whisper base model, about 150 MB) the first time
it's used, from the official release pages, checked against fixed SHA-256 fingerprints.

## Test build

`.\build.ps1 -Test -Out test` adds the preview walk-throughs and test switches (`DI_*` environment
variables, see `src\TestHooks.cs` and `src\Preview.cs`). The normal build contains none of them.

## Where things live

| What | Where |
|---|---|
| Settings, Shelf list, caches | `%LOCALAPPDATA%\Sapa` |
| Logs | `%LOCALAPPDATA%\Sapa\logs` |
| Your own lyrics files | `Documents\Lyrics` |
| Startup | scheduled task **Sapa** (sign-in, unlock, and every 5 minutes as a safety net) |

## Project layout

- `src/`: all the C# and XAML (`AppInfo.cs` holds the name and version)
- `installer/`: Install.ps1 and Uninstall.ps1
- `tools/make-icon.ps1`: draws the app icon
