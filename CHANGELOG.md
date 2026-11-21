# CapWorks changelog

## 0.3.0
- CapWorks is the new name of this recorder, now released publicly as part of the Works apps. It keeps working the same way: pick a game or program, press Record.
- Recordings stay on your PC. The upload to a team website is gone, and so is its button.
- Its settings file is CapWorks.settings.json, beside CapWorks.exe. BaseWorks installs and updates it from GitHub Releases.
- A new icon.
- A new look, the same one the other Works apps have: a coloured bar (the spine) down the left edge, a top bar, a toolbar and a status bar. Nothing was taken away; here is where things moved:
  - The big title and the icon are now the spine: the icon at the top, "CapWorks" set vertically below it. The line under the title ("Record a game or program, light on your PC") is gone.
  - The Settings button moved to the spine, at the bottom (the gear). Open recordings folder is a button in the toolbar and also a folder button in the spine. Refresh is in the toolbar.
  - The encoder chip ("HEVC · NVENC · light · …") moved from the header to the status bar, and the encoder's name also shows at the top right. The elapsed time shows at the top right as well as in the Recording panel.
  - The windows list is the Windows panel, with its count in the panel's title. Record and Stop, the big clock and the status line are in the Recording panel under it.
  - The start/stop key (Ctrl+Alt+R) moved from the bottom left to the right end of the toolbar, and is written Ctrl+Alt+R.
  - Six small buttons in the spine (Ba, Cl, Ro, Vo, Ca, Le) open or switch to the other Works apps. A button is dimmed when that app can't be opened from here; press it and CapWorks says "Install BaseWorks to switch apps".
  - Ctrl K opens a list of commands (start or stop recording, refresh, open the recordings folder, settings, switch app). There is a Search commands button for it at the top right.
  - Only one CapWorks runs at a time. Starting a second one brings the open window forward (it is restored first if it was minimized).
  - Themes are now Light (the default), Dark and High contrast. Your old choice is kept: Console, Midnight and OD green become Dark, Paper becomes Light. "Accent colour" is now "App colour" and starts as CapWorks blue; the colour swatches and the hue slider are still there. Your saved app colour is kept.
  - Labels are in sentence case (Windows, Recording, Encoder, Settings pages Recording and Appearance), no more capital-letter labels, and the fonts are Segoe UI and Cascadia Mono.

## 0.2.0
- Records with OBS Studio's engine (libobs, from OBS Studio 32.2.2, unchanged). CapWorks is now open source (GPL-2.0-or-later) and is not made or endorsed by the OBS Project.
- Game capture is the new default: OBS's own hook copies each frame inside the game, the way OBS and Medal record games, instead of competing with the game for the GPU. Programs that can't be hooked fall back to window capture by themselves after a few seconds.
- Sound: the chosen program's own sound (or everything the PC plays), and the microphone if you turn it on. With the mic on, recordings have three tracks: Mix, Game and Mic.
- Settings: Capture (game capture, this window, or the whole screen), Sound and Microphone are new; Frame rate is gone (recordings are always a steady 60 fps). The whole-screen choice now follows Resolution too.
- Recordings are written as MP4 from the start, in a form that still plays if the PC crashes; there is no more .mkv step on Stop.
- The recording engine starts when the Recorder opens (a second or two; Record is ready after it), so starting a recording is quick. Open the Recorder before the game for the smoothest start.
- Windows on an HDR monitor record with their true colours.
- The ffmpeg folder is gone; the program now carries the OBS files it uses, their licences and THIRD-PARTY-NOTICES.md.

## 0.1.3
- A Settings window (the Settings button by Refresh): Light or Quality encoder, Native, 1080p or 720p, This window or the whole screen, steady 60 fps or only real frames, GPU priority. Changes apply to the next recording and are saved at once; the header shows what is active.
- Appearance in Settings, as in the other Works apps: five themes (Console, Midnight, OD green, Paper, High contrast) and an accent (the theme's own, a swatch or a hue slider), applied live. The app icon keeps its own colours.
- Your choices are kept in their own file (Recorder.prefs.json beside the Recorder's data) that BaseWorks never rewrites. A damaged file says so and the defaults are used.
- Easier on the GPU by default: the light encoder, normal GPU priority, and the encoder is chosen from the graphics card's maker without a test encode (another encoder is tried, and the status line says so, only if the first one doesn't start).
- A start/stop key (Ctrl+Alt+R, or Ctrl+Alt+Shift+R if that is taken) and a short beep on start and stop, and the Recorder's own icon.

## 0.1.2
- Screen capture switch (`"CaptureMethod": "screen"` in CapWorks.settings.json): records the whole monitor the chosen window is on.
- Variable frame rate switch (`"FrameRateMode": "vfr"`): only real frames, with their real times, no repeated frames.

## 0.1.1
- The window shows whether the recording is keeping up ("Keeping up" or "Falling behind: 0.53x real time").
- One small log per recording (settings, GPU priority, a progress line every second, how Stop went); the newest 20 are kept.
- ffmpeg is given a higher GPU priority so a busy game starves it less.
- Safer Stop: asks for a closing frame, and gives ffmpeg up to 30 seconds to finish writing before anything is ended.
- Settings switches for the encoder profile (standard or gentle), the video height (native, 1080 or 720) and GPU priority.

## 0.1.0
- Video recording of one chosen window: pick a window, Record, Stop; HEVC at 60 fps, saved as an MP4.
