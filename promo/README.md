# Sapa promo videos

Everything here is drawn in code: no video editor, no stock footage, no licensed music.

| File | What it makes |
|---|---|
| `Buddy.cs` | **"Sapa, your desktop buddy"**: the final promo (31 s, 1080x1920, 60 fps, motion blur) |
| `Music2.cs` | its soundtrack: original 120 BPM track, soft sound effects and the two-note sound logo |
| `Storyboard.cs` | the storyboard pictures for that video |
| `Render.cs`, `Music.cs` | the first, dark feature-tour promo (55 s) and its soundtrack |
| `assets/` | Sapa's real visuals, captured at 3x with demo content (made-up song, sample files) |

## Rebuild

```powershell
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "-lib:$fw\WPF", "-r:PresentationCore.dll", "-r:PresentationFramework.dll", "-r:WindowsBase.dll", "-r:System.Xaml.dll"
& "$fw\csc.exe" -nologo -optimize+ -out:Music2.exe Music2.cs
& "$fw\csc.exe" -nologo -optimize+ -out:Buddy.exe @wpf Buddy.cs
.\Music2.exe music2.wav
.\Buddy.exe <path to ffmpeg.exe> music2.wav ..\out\Sapa-Promo-Buddy-Soft.mp4   # about 7 minutes
.\Buddy.exe --stills <folder> 1.5,7.6,22.8                                       # quick review pictures
```

Needs FFmpeg (`winget install Gyan.FFmpeg`).

## Re-capturing the visuals

`assets/` comes from the test build of Sapa (`src/PromoCapture.cs`, test build only):
set `DI_DATADIR` to an empty folder, `DI_PROMO_DIR` to the output folder and `DI_PROMO_FILES` to a
folder of sample files, then run `build.ps1 -Test`'s `Sapa.exe`. It poses every state and saves each as
a transparent PNG.

The song "Midnight Drive" by "Neon Coast", its lyrics and the album art are made up for the demo.
