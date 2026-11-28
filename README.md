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

## Build

Needs only Windows (the C# compiler for .NET Framework 4.8 ships with it):

```powershell
.\build.ps1          # -> out\Sapa.exe
```

## Install / uninstall

```powershell
Copy-Item out\Sapa.exe, installer\Uninstall.ps1 installer\   # put the files next to Install.ps1
.\installer\Install.ps1                                       # -> %LOCALAPPDATA%\Programs\Sapa
```

Uninstall from **Settings > Apps > Installed apps > Sapa**.

Lyrics Auto-sync also needs a `whisper` folder next to `Sapa.exe` with `whisper-cli.exe`, its DLLs
and `ggml-base.bin` (see THIRD-PARTY-NOTICES.md).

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
