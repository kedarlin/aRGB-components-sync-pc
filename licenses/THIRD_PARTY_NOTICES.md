# Third-party software

aRGB Sync is licensed under the GNU General Public License v3.0 (see `LICENSE.txt`).
It ships with the following third-party software.

## OpenRGB 1.1

- Bundled unmodified in the `openrgb` folder (portable Windows x64 build, commit 8e16de2).
- License: GNU General Public License v2.0 or later; full text in `OpenRGB-GPL-2.0.txt`.
- Source code: https://codeberg.org/OpenRGB/OpenRGB/releases/tag/release_1.1

The experimental graphics card lighting (`src/ArgbSync.Core/Gpu`) is written for aRGB Sync, but the
lighting chip's register map, its identity test and the NVIDIA I2C request layout come from OpenRGB's
ENE SMBus and NvAPI support (GPL-2.0-or-later, Copyright the OpenRGB contributors).

## Chakra Petch font

- Built into the app unmodified (Regular, Medium, SemiBold and Bold), Copyright 2018 The Chakra Petch Project Authors.
- License: SIL Open Font License 1.1; full text in `ChakraPetch-OFL.txt`.
- Source: https://github.com/m4rc1e/Chakra-Petch

## Libraries built into the app

| Library | Used for | License |
|---|---|---|
| [OpenRGB.NET](https://github.com/diogotr7/OpenRGB.NET) | Talking to OpenRGB | MIT |
| [NAudio](https://github.com/naudio/NAudio) | Capturing what the PC plays | MIT |
| [WPF-UI](https://github.com/lepoco/wpfui) | Windows 11 style controls and themes | MIT |
| [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon) | Tray icon | MIT |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | UI data binding helpers | MIT |
| [Velopack](https://github.com/velopack/velopack) | Installer and updates | MIT |
| [System.Management](https://github.com/dotnet/runtime) | Reading hardware ids for the "my device isn't listed" report | MIT |
| [.NET runtime and WPF](https://github.com/dotnet/runtime) | Runs the app (bundled, so users install nothing) | MIT |
