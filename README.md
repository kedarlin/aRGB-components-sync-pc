# RGB Visualizer

Make your PC's RGB lighting pulse to the music, from one Windows app. It controls any lighting that [OpenRGB](https://openrgb.org) supports: case fans, motherboard headers, LED strips, RAM, keyboards and more.

## Features

- **Music-reactive lighting**: listens to whatever your PC is playing and pulses your lights on the bass (kick drums, basslines). Quiet and loud songs both use the full brightness range.
- **Brightness in steps**: 0, 25, 50, 75 and 100%. While the visualizer runs, the slider sets its maximum brightness.
- **Works with your hardware, not one board**: lists every RGB device OpenRGB finds. Choose which lights follow the music, and set how many LEDs are on each addressable (ARGB) header.
- **Handles vendor RGB software**: detects programs that fight for the same lights (MSI Mystic Light, ASUS Armoury Crate / Aura, Corsair iCUE, Logitech G HUB, NZXT CAM, Gigabyte RGB Fusion, SignalRGB) and offers to pause them.
- **Nothing else to install**: OpenRGB and the Python backend are bundled inside the installer. If you already run OpenRGB, the app uses yours instead.

## Install (for users)

**Requirements:** Windows 10 or 11, 64-bit.

1. Go to the [latest release](https://github.com/kedarlin/aRGB-components-sync-pc/releases/latest) and download **`RGB Visualizer Setup <version>.exe`**.
   Prefer not to install? Download the portable **`RGB Visualizer <version>.exe`** instead and run it directly.
2. Run the installer. Windows may show "Windows protected your PC" because the app isn't code-signed yet: click **More info → Run anyway**.
3. Open **RGB Visualizer** from the Start menu or desktop shortcut.

### First-time setup

1. Click the **chip icon** (Devices) in the top-right corner.
2. Fan and LED-strip headers (ARGB) start at **0 LEDs**. Enter how many LEDs are connected to each header you use, then click **Save**. The count is in your fan or strip specs (many ARGB fans have 8–16 LEDs each; with a splitter hub, enter the LEDs of a single fan if they all mirror each other).
3. Tick the zones you want to follow the music. By default, every zone with LEDs is used.
4. Back on the dashboard, pick a brightness and click **Start Visualizer**, then play some music.

### If a yellow banner appears

A banner like *"MSI Mystic Light is running and may override your colors"* means another RGB program is also controlling your lights, and whichever wrote last wins.

- **Pause it** stops that program's lighting services. Windows asks for admin permission once. It stays paused until you click **Resume** or restart your PC.
- **Ignore** hides the warning (you can show it again under Settings).

### Lights missing?

RAM and some motherboard lighting need the free [PawnIO](https://pawnio.eu) driver, and OpenRGB running as administrator (for example, OpenRGB's own installer with the background-service option). USB lighting controllers, fans on ARGB headers, keyboards and mice work without it.

## Troubleshooting

| Problem | What to do |
| --- | --- |
| "No lighting zones selected" or the fans stay dark | Open **Devices** and set the LED count for your fan headers (they start at 0). |
| Colors flicker or change back on their own | Another RGB program is in control. Use **Pause it** on the yellow banner, or close that program. |
| "OpenRGB found no RGB devices" | Your hardware may not be supported by OpenRGB, or needs PawnIO (see above). Check the supported-device list on [openrgb.org](https://openrgb.org). |
| The visualizer runs but lights don't react | Make sure audio is playing through your **default** output device. The app listens to the default device when you press Start. |
| "Can't reach the backend on port 5000" | Another program is using port 5000, or the app's backend failed to start. Restart the app. |

## For developers

### Prerequisites

- Windows 10/11 (64-bit)
- Python 3.14 (the version the project is developed and tested with)
- Node.js (tested with v26)

### Setup

```powershell
git clone https://github.com/kedarlin/aRGB-components-sync-pc.git
cd aRGB-components-sync-pc

# Python backend, in a virtual environment at the repo root (the app looks for .venv there)
python -m venv .venv
.venv\Scripts\python -m pip install -r backend\requirements.txt

# Electron + React app
cd app
npm install

# Bundled OpenRGB (pinned 1.1 portable build, SHA-256 verified); only needed
# if you don't already run OpenRGB with its SDK server on port 6742
npm run fetch-openrgb
```

### Run in development

```powershell
cd app
npm start
```

This starts the React dev server on port 3000 and the Electron window. Electron starts OpenRGB (if none is running) and the Python backend on `127.0.0.1:5000`. The React dev server forwards `/api` requests to the backend.

You can also run the pieces separately: `.venv\Scripts\python backend\server.py`, then `npm run react-start` in `app`, and open http://localhost:3000.

### Build the installer

```powershell
.venv\Scripts\python -m pip install pyinstaller
cd app
npm run build-win
```

This downloads OpenRGB if needed, builds the React UI, packages the backend into `server.exe` with PyInstaller, and writes the installer and portable `.exe` to `app/dist/`.

### How it fits together

```
Electron (app/main.js)
 ├─ starts OpenRGB headless on 127.0.0.1:6742 (or reuses one that's already running)
 ├─ starts the backend (server.exe, or backend/server.py in development)
 └─ shows the UI, served by the backend at http://127.0.0.1:5000

Backend (backend/server.py, Flask)
 ├─ talks to OpenRGB over its SDK (openrgb-python)
 ├─ captures system audio via WASAPI loopback (soundcard) and runs an FFT for bass
 └─ detects/pauses vendor RGB software (backend/conflicts.py)
```

### Project structure

```
backend/
  server.py           Flask API, OpenRGB control, audio visualizer
  conflicts.py        Detection and pausing of vendor RGB software
  requirements.txt
app/
  main.js             Electron entry: starts OpenRGB and the backend, opens the window
  scripts/            fetch-openrgb.ps1 (pinned, hash-checked OpenRGB download)
  licenses/           Third-party notices shipped with the app
  public/index.html
  src/
    App.jsx           Layout, status polling, Settings panel
    components/       Dashboard, DevicesPanel, ConflictBanners, BassVisualizerBar
    styles/
```

### API (backend, `127.0.0.1:5000`)

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/api/status` | Brightness, visualizer state, bass/peak levels, last error |
| POST | `/api/brightness` | `{ "brightness": 0-100 }` |
| POST | `/api/visualizer/start`, `/api/visualizer/stop` | Start or stop the music visualizer |
| GET / PUT | `/api/settings` | App settings (`auto_start`, `tray_behavior`) |
| GET | `/api/devices` | Devices and zones from OpenRGB, with LED counts and selection |
| PUT | `/api/devices/selection` | `{ "targets": [zone keys] }`, or `null` for every lit zone |
| POST | `/api/devices/zone-size` | `{ "key": zone key, "size": LED count }` |
| GET | `/api/conflicts` | Vendor RGB software that is running, paused or ignored |
| POST | `/api/conflicts/<id>/<action>` | `action` is `pause`, `resume`, `ignore` or `unignore` |

### Settings location

- Installed app: `%APPDATA%\rgb-visualizer\settings.json` (the bundled OpenRGB keeps its config in `%APPDATA%\rgb-visualizer\openrgb`).
- Development: `backend\settings.json`.

## Known limitations

- Windows only.
- The lighting color is fixed (pink) for now; color choice and effect modes are planned.
- The **Auto-start** and **Tray behavior** options in Settings are saved but not wired up yet.
- The installer isn't code-signed, so Windows SmartScreen warns on first run.
- Tested on an MSI Mystic Light motherboard controller. Other hardware should work wherever OpenRGB supports it, but hasn't been tested yet.

## License

GPL-3.0. See [LICENSE](LICENSE).

The app bundles OpenRGB 1.1 (GPL-2.0, [source](https://codeberg.org/OpenRGB/OpenRGB/releases/tag/release_1.1)) and other open-source components. See [app/licenses/THIRD_PARTY_NOTICES.md](app/licenses/THIRD_PARTY_NOTICES.md).
