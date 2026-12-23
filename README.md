# aRGB Sync

[![CI](https://github.com/kedarlin/aRGB-components-sync-pc/actions/workflows/ci.yml/badge.svg?branch=develop)](https://github.com/kedarlin/aRGB-components-sync-pc/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/kedarlin/aRGB-components-sync-pc)](https://github.com/kedarlin/aRGB-components-sync-pc/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/kedarlin/aRGB-components-sync-pc/total)](https://github.com/kedarlin/aRGB-components-sync-pc/releases)
[![License: GPL-3.0](https://img.shields.io/github/license/kedarlin/aRGB-components-sync-pc)](LICENSE)
[![PRs welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)](CONTRIBUTING.md)
[![Sponsor](https://img.shields.io/github/sponsors/kedarlin?label=Sponsor&logo=githubsponsors&color=ea4aaa)](https://github.com/sponsors/kedarlin)

Make your PC's RGB lighting pulse to the music, from one native Windows app. It controls any lighting that [OpenRGB](https://openrgb.org) supports: case fans, motherboard headers, LED strips, RAM, keyboards and more.

![A dark desk with a monitor running aRGB Sync and a glass-sided PC beside it: the fans, cooler, graphics card, keyboard and mouse all glow in the purple picked in the app](docs/images/pc-setup.jpg)

![The aRGB Sync dashboard: a neon city that moves with the music, above the effects, color, brightness and music sync controls](docs/images/dashboard.png)

## Features

- **Any color**: drag the color bar and make it whiter with a slider, pick a preset swatch, or type a hex code like `#FF8800`. Save up to 8 favorites to your own palette.
- **Effects**: Static, Breathing, Rainbow cycle (all lights move through the rainbow together) and Rainbow wave (one rainbow that flows across all your lights, from the fans and strips into the graphics card), with a speed setting for the moving ones.
- **Music sync**: listens to whatever your PC is playing and pulses your lights on the bass (kick drums, basslines). It works on top of any effect, so a rainbow wave can pulse to the beat too. Quiet and loud songs both use the full brightness range. Switching between speakers and headphones keeps working.
- **A city that plays your music**: the dashboard shows a neon skyline whose buildings are the music's levels, in the colors your lights show. Move the mouse over it or click it to play with it. It stops drawing when the window is hidden or minimized.
- **Brightness in steps**: Off, 25, 50, 75 and 100%. With music sync on, it sets how bright the beats get.
- **Light on your PC**: animations run at 30 fps by default, which looks smooth and uses about half the processor time. Switch to 60 fps in Settings → Performance.
- **Works with your hardware, not one board**: lists every RGB device OpenRGB finds. Choose which lights to control, and set how many LEDs are on each addressable (ARGB) header.
- **Graphics cards OpenRGB doesn't list yet (experimental)**: turn on Settings → *Find unlisted graphics cards* to light ASUS NVIDIA cards that OpenRGB doesn't recognize yet, such as new models. The app first checks the card's lighting chip by only reading from it, and controls it only if the check passes.
- **"My device isn't listed" report**: on the Devices page, one click gathers your hardware's model ids (no serial numbers) for a GitHub issue, so support can be added.
- **Handles vendor RGB software**: detects programs that fight for the same lights (MSI Mystic Light, ASUS Armoury Crate / Aura, Corsair iCUE, Logitech G HUB, NZXT CAM, Gigabyte RGB Fusion, SignalRGB) and offers to pause them.
- **Runs in the background**: closing the window keeps your lights going from the tray, and it can start with Windows.
- **Dark, light or your Windows theme**, with an accent that follows the color of your lights.
- **Nothing else to install**: OpenRGB and the .NET runtime are bundled. If you already run OpenRGB, the app uses yours instead.
- **Updates itself** from GitHub Releases (Settings → Check for updates).

## Install (for users)

**Requirements:** Windows 10 or 11, 64-bit. No admin rights needed.

1. Go to the [latest release](https://github.com/kedarlin/aRGB-components-sync-pc/releases/latest) and download **`aRGBSync-win-Setup.exe`**.
   Prefer not to install? Download **`aRGBSync-win-Portable.zip`**, unzip it anywhere and run **`aRGB Sync.exe`**.
2. Run the installer. Windows may show "Windows protected your PC" because the app isn't code-signed yet: click **More info → Run anyway**.
3. The app opens when installation finishes. Next time, open **aRGB Sync** from the Start menu or desktop shortcut.

To uninstall, use **Settings → Apps → Installed apps → aRGB Sync** in Windows.

### First-time setup

1. Open **Devices** in the sidebar.
2. Fan and LED-strip headers (ARGB) start at **0 LEDs**. Enter how many LEDs are connected to each header you use, then click **Save**. The count is in your fan or strip specs (many ARGB fans have 8–16 LEDs each; with a splitter hub, enter the LEDs of a single fan if they all mirror each other).
3. Tick the zones you want to control. By default, every zone with LEDs is used.
4. Back on the **Dashboard**, pick an effect and a color, set the brightness, and turn on **Music sync** if you want the lights to follow the music.

For video, select **Ambience**, then choose **Select video area** and drag around the picture to exclude browser controls and sidebars. Keep that area visible and select it again if you move or resize the player. The selection lasts until you quit the app or choose **Use active window**. The lights take the color that stands out most, even when a duller one fills more of the picture. They dim in dark scenes and go off when the picture is almost entirely black. Turn on **Music sync** to pulse the captured colors with the beat.

### If a yellow banner appears

A banner like *"MSI Mystic Light is running"* means another RGB program is also controlling your lights, and whichever wrote last wins.

- **Pause it** stops that program's lighting services. Windows asks for admin permission once. It stays paused until you click **Resume** or restart your PC.
- **Ignore** hides the warning (you can show it again under Settings).

### Lights missing?

RAM and some motherboard lighting need the free [PawnIO](https://pawnio.eu) driver, and OpenRGB running as administrator (for example, OpenRGB's own installer with the background-service option). USB lighting controllers, fans on ARGB headers, keyboards and mice work without it.

Graphics card missing? If it's an ASUS NVIDIA card, try Settings → *Find unlisted graphics cards*. Otherwise, or if that doesn't find it, click **My device isn't listed** at the bottom of the Devices page. It builds a report of your hardware's model ids that you can review, then send as a GitHub issue. New devices are added to OpenRGB this way, which helps every OpenRGB user.

## Troubleshooting

| Problem | What to do |
| --- | --- |
| "No lighting zones selected" or the fans stay dark | Open **Devices** and set the LED count for your fan headers (they start at 0). |
| Colors flicker or change back on their own | Another RGB program is in control. Use **Pause it** on the yellow banner, or close that program. |
| "OpenRGB found no RGB devices" | Your hardware may not be supported by OpenRGB, or needs PawnIO (see above). Check the supported-device list on [openrgb.org](https://openrgb.org). |
| Music sync is on but the lights don't react | Make sure audio is playing through your **default** output device in Windows sound settings. |
| Something else | **Settings → Open log folder** and attach `app.log` to a [GitHub issue](https://github.com/kedarlin/aRGB-components-sync-pc/issues). |

## For developers

Want to contribute? Start with [CONTRIBUTING.md](CONTRIBUTING.md): it covers the branch flow, pull request rules and test builds. The short version is below.

### Prerequisites

- Windows 10/11 (64-bit)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`winget install Microsoft.DotNet.SDK.10`)
- Any editor: Visual Studio 2026, Rider, or VS Code with the C# Dev Kit

### Setup and run

```powershell
git clone https://github.com/kedarlin/aRGB-components-sync-pc.git
cd aRGB-components-sync-pc

# Bundled OpenRGB (pinned 1.1 portable build, SHA-256 verified). Only needed if you
# don't already run OpenRGB with its SDK server on port 6742.
powershell -NoProfile -ExecutionPolicy Bypass -File build/fetch-openrgb.ps1

dotnet run --project src/ArgbSync.App
dotnet test --project tests/ArgbSync.Core.Tests
```

Useful environment variables while developing:

| Variable | Effect |
| --- | --- |
| `ARGB_SYNC_DATA_DIR` | Use another folder for settings and logs, e.g. to try the first-run experience without touching your own setup. |
| `OPENRGB_PORT` | Talk to (or start) OpenRGB on another port, e.g. `6743` to test the bundled OpenRGB while yours keeps running on 6742. |

### Build the installer

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/publish.ps1
```

It uses the version in `Directory.Build.props` (pass `-Version x.y.z` to override). This downloads OpenRGB if needed, publishes the app self-contained, and uses [Velopack](https://velopack.io) to write `aRGBSync-win-Setup.exe`, `aRGBSync-win-Portable.zip` and the update files to `artifacts/releases/`. That's for trying a build locally: real releases are built and uploaded by the Release workflow when a release PR merges into `main` (see [CONTRIBUTING.md](CONTRIBUTING.md#versions-and-releases)).

### How it fits together

```
aRGB Sync (one process)
 ├─ OpenRgbHost      starts the bundled OpenRGB headless on 127.0.0.1:6742, or reuses one already running
 ├─ RgbController    talks to OpenRGB over its SDK (OpenRGB.NET): devices, zones, LED counts, colors
 ├─ LightingEngine   one loop (30 or 60 fps) that owns the lights: renders the chosen effect (Effects),
 │                   scaled by brightness and, in music sync, by the beat pulse
 │    └─ LoopbackCapture + BassAnalyzer   system audio (NAudio, WASAPI loopback) → FFT → bass pulse,
 │                                        and levels for the skyline (SpectrumAnalyzer)
 ├─ DirectGpuLights  experimental: drives graphics cards OpenRGB doesn't list yet (ASUS Aura chip,
 │                   over the NVIDIA driver's I2C access), after a read-only identity check
 ├─ VendorSoftwareService   finds and pauses vendor RGB software
 ├─ SkylineRenderer  draws the dashboard's city into a bitmap; it only reads from LightingEngine
 └─ WPF window (WPF-UI) + tray icon
```

### Project structure

```
src/
  ArgbSync.Core/        Everything that isn't UI
    Audio/              Loopback capture, FFT, bass analysis
    Lighting/           The lighting loop, effects and color math
    Visuals/            The skyline on the dashboard
    Diagnostics/        The "my device isn't listed" hardware report
    Gpu/                Experimental direct graphics card lighting
    OpenRgb/            OpenRGB connection, device list, bundled-OpenRGB startup
    Settings/           settings.json load/save
    Vendors/            Vendor RGB software detection and pause/resume
  ArgbSync.App/         WPF app
    ViewModels/         Logic behind each page
    Views/              Main window, Dashboard, Devices and Settings pages
tests/
  ArgbSync.Core.Tests/  Unit tests (xUnit)
build/
  fetch-openrgb.ps1     Pinned, hash-checked OpenRGB download
  publish.ps1           Installer and portable build
  make-icon.ps1         Regenerates the app icon
licenses/               Third-party notices shipped with the app
```

### Settings location

`%APPDATA%\aRGB Sync\` holds `settings.json`, `app.log`, and the bundled OpenRGB's config (`openrgb\`). Settings from the earlier Electron version (`%APPDATA%\rgb-visualizer\settings.json`) are imported on first run.

## Known limitations

- Windows only.
- The installer isn't code-signed, so Windows SmartScreen warns on first run.
- Tested on an MSI Mystic Light motherboard controller. Users have also reported a mouse and a DualShock 4 (PS4) controller syncing. Other hardware should work wherever OpenRGB supports it.

## Contributing

Bug reports, device reports, ideas and pull requests are all welcome.

- [Report a bug](https://github.com/kedarlin/aRGB-components-sync-pc/issues/new?template=bug_report.yml) or [a device that isn't detected](https://github.com/kedarlin/aRGB-components-sync-pc/issues/new?template=device_support.yml)
- [Suggest a feature](https://github.com/kedarlin/aRGB-components-sync-pc/issues/new?template=feature_request.yml)
- Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request
- Please follow the [Code of Conduct](CODE_OF_CONDUCT.md)
- Found a security problem? See [SECURITY.md](SECURITY.md) and report it privately

## Support the project

aRGB Sync is free and always will be. If it brightens up your setup and you'd like to help keep it going, you can [sponsor it on GitHub](https://github.com/sponsors/kedarlin). A star on the repo helps too: it makes the project easier for other people to find.

## License

GPL-3.0. See [LICENSE](LICENSE).

The app bundles OpenRGB 1.1 (GPL-2.0, [source](https://codeberg.org/OpenRGB/OpenRGB/releases/tag/release_1.1)) and other open-source components. See [licenses/THIRD_PARTY_NOTICES.md](licenses/THIRD_PARTY_NOTICES.md).
