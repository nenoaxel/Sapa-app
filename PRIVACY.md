# Sapa privacy note

No account, no ads, no tracking, no analytics. Nothing that reaches the internet or watches your
folders happens until you've made your choices on the first-run welcome screen, and every feature
below can be switched off in **Settings**.

## What leaves your PC, and only for features you switched on

| Feature | Sent to | What is sent |
|---|---|---|
| Weather for where you are | Open-Meteo (weather, air quality); BigDataCloud (place name); MET Norway as a backup | your approximate location, rounded to about 1 km |
| …when Windows Location is off | ipwho.is | nothing beyond the request itself; it estimates a rough area from your internet connection |
| Weather for a typed city | Open-Meteo | the city name |
| Find song lyrics | LRCLIB | title, artist and length of the song that's playing |
| Second clock exchange rate | ExchangeRate-API | the two currency codes |

Like any website you visit, these services can see your IP address when Sapa contacts them.

## What stays on your PC

- Settings, the Shelf list, cached lyrics and logs: `%LOCALAPPDATA%\Sapa`
- Your own lyrics files: `Documents\Lyrics`
- Downloads and screenshots pop-ups: Sapa only notices new files in those folders; files on the
  Shelf are links to the originals, nothing is copied or uploaded
- Camera and microphone indicator: read from Windows' own records of which apps use them
- Lyrics Auto-sync: records what your speakers play only while you use it, works out the timing on
  your PC (whisper.cpp), and deletes the recording afterwards

## Removing it

Uninstalling (Settings > Apps > Sapa) removes Sapa's program files, settings, cache and logs. Your
own lyrics files and the files you put on the Shelf are left where they are.
