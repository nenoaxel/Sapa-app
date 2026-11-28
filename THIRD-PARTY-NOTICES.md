# Third-party software and services

## Bundled (only when the optional lyrics Auto-sync is included)

- **whisper.cpp** (https://github.com/ggml-org/whisper.cpp), MIT License, Copyright (c) the
  ggml authors. The full license text must ship with any release that includes `whisper\`.
- **Whisper model weights** (`ggml-base.bin`, converted from OpenAI Whisper), MIT License,
  Copyright (c) OpenAI.

## Online services Sapa uses (no accounts; nothing personal is sent beyond what's listed)

| Service | Used for | What it receives | Terms to keep in mind |
|---|---|---|---|
| Open-Meteo (open-meteo.com) | weather, air quality, city search | approximate location | free tier is for **non-commercial** use |
| MET Norway (api.met.no) | backup weather | approximate location | asks apps to identify themselves (User-Agent with a website or contact) |
| BigDataCloud | place name for a location | approximate location | client-side reverse-geocoding terms |
| ipwho.is | rough location when Windows Location is off | your IP address (implicitly) | free for non-commercial use |
| ExchangeRate-API (open.er-api.com) | second-clock exchange rate | the two currency codes | asks for attribution: "Rates By Exchange Rate API" |
| LRCLIB (lrclib.net) | synced lyrics | song title, artist and length | community lyrics database |

To do before a public release: double-check each service's current terms, add the attributions
in the app's About screen, and give the User-Agent a project website.
