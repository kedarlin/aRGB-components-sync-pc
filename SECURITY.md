# Security policy

## Supported versions

Security fixes go into the latest release. Installed copies update themselves (**Settings → Check for updates**), so please update before reporting.

| Version | Supported |
| --- | --- |
| Latest release | Yes |
| Older releases | No |

## Reporting a vulnerability

**Please don't open a public issue for security problems.** Report them privately instead:

1. Open the repository's [Security tab](https://github.com/kedarlin/aRGB-components-sync-pc/security).
2. Choose **Report a vulnerability** and describe the problem, how to reproduce it, and what an attacker could do with it.

You'll get a reply within 7 days. Once a fix is released, we'll credit you in the release notes, unless you'd rather stay anonymous.

## What's in scope

aRGB Sync runs on your own PC, and some of its parts are sensitive:

- **It talks to OpenRGB over a local network port** (127.0.0.1:6742 by default), and starts its bundled copy of OpenRGB when none is running.
- **It writes to hardware directly** in the experimental graphics card support, through the NVIDIA driver's I2C access.
- **It can pause vendor RGB software.** This stops Windows services, so Windows asks for administrator permission.
- **It updates itself** from this repository's GitHub releases.
- **It listens to audio playing on your PC** for music sync, and keeps it in memory only.

Problems such as another program being able to control these parts, an update being tampered with, or data leaving the PC are all in scope.

Bugs in OpenRGB itself should go to the [OpenRGB project](https://codeberg.org/OpenRGB/OpenRGB/issues).
